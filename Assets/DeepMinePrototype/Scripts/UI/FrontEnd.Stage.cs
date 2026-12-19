using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The hiring office covers the last mine position between digs. Skills is a full-screen web of icons: a click
    /// on one opens a card right above it with its name, what one more level changes (the number in bold) and one wide
    /// button carrying the price.
    /// </summary>
    public sealed partial class FrontEnd
    {
        private const float StageFade = 0.35f;
        /// <summary>The panel on the right between digs: this share of the screen's width, at any size or aspect.</summary>
        public const float HubShare = 0.384f;
        private const float HubActionWidth = StripWidth - 32f;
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

        private sealed class SkillNode
        {
            public UpgradeDef Def;
            /// <summary>Zero-based tile in this skill's chain.</summary>
            public int Tier;
            /// <summary>The levels this tile sells, 1-based, inclusive.</summary>
            public int First;
            public int Last;
            /// <summary>Every level of this tile is bought: the next tile of the chain opens.</summary>
            public bool Done;
            public UiKit.UiButton Button;
            public Image Icon;
            public Image Badge;
            public Image BadgeBack;
            /// <summary>The tile face reflects the pinned choice and its unlock requirements.</summary>
            public Image Face;
            /// <summary>The yellow rim closes when the next level can be bought.</summary>
            public Image Rim;
            /// <summary>The rim gauge: five bars round the edge (top right half, right, bottom, left, top left half).</summary>
            public RectTransform[] Bars;
            public float FillShown = -1f;
            public bool HoverShown;
            public Image Check;
            public Image Mount;
            public Text Level;
            public Sprite Glyph;
            public Vector2 Centre;
            public int[] Links;
            public SkillRail[] Rails;
            public RectTransform Pocket;
            public Text Legend;
            public RectTransform Caption;
            public float CaptionWidth;
            /// <summary>Seconds into the appearance (line, then tile); below zero: none running.</summary>
            public float AppearT = -1f;
            /// <summary>Seconds into the bounce after a purchase; below zero: none running.</summary>
            public float BuyT = -1f;
            /// <summary>When the tile starts to pop: after the lines when they came with it, at once when they were there.</summary>
            public float PopAt;
            public int Reveal = -1;
            public long Key = long.MinValue;
            public bool Owned;
            /// <summary>Bottom left while the tile waits for another skill: that skill's glyph and the level it needs.</summary>
            public Image NeedIcon;
            public Text NeedLevel;
            /// <summary>The skill the badge names (null: no badge).</summary>
            public string NeedId;
            /// <summary>Over the need glyph when the skill it waits for is a crew one (player and crew share glyphs).</summary>
            public Image NeedCrew;
            /// <summary>Shown last time as waiting for another skill: the wait ending plays the appearance (the "finally").</summary>
            public bool Waited;
            /// <summary>Seconds into the rim's one flash that says "this opens the tile you looked at"; below zero: none.</summary>
            public float PulseT = -1f;
        }

        /// <summary>
        /// A faint straight line from the tile that holds a needed level to the tile that waits for it (UpgradeDef.needs),
        /// drawn only for close pairs; a far need is told by the badge, the card and the flash.
        /// </summary>
        private sealed class SkillNeedLine
        {
            public SkillRail Line;
            public int From;
            public int To;
            public string Id;
            public int Level;
            public int Shown = -1;
        }

        private StagePhase stageSeen = StagePhase.Running;
        private bool stageBusy;
        private RectTransform fadeRoot;
        private CanvasGroup fadeGroup;
        private RectTransform hubRoot;
        /// <summary>Between digs, once the stage's depth is dug: pays for the next stage (null when there is nothing to pay).</summary>
        private UiKit.UiButton hubUnlock;
        private Text hubBalance, hubIncome, hubIncomeLabel;
        private Text officeStratum, officeDepth;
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
            get { return WorkshopOpen || StaffOpen || SkillWebOpen || resumeRoot != null || OilEndingOpen || RelicBookOpen || LampOpen; }
        }

        public bool StageFading
        {
            get { return stageBusy; }
        }

        /// <summary>Escape between digs: closes the card, then the web. True if it did something.</summary>
        public bool StageBack()
        {
            if (PlacingCrewSign) { CancelCrewSign(); return true; }
            if (WorkshopOpen) { CloseWorkshop(); MineAudio.Cue("back"); return true; }
            if (StaffOpen) { if(!TryBackFromStaffPromotion()) CloseStaff(); return true; }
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
                CloseOilEnding();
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
            TickRelicSignal(dt);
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
                // A sheet, the main menu or a full-screen page opens over the buttons: they step aside while it is up.
                bool sheet = hud.Panels.Open != PanelId.None || SystemOpen || host.MenuOpen || (StagePageOpen && !StaffOpen);
                if (sheet != hubHiddenForSheet)
                {
                    hubHiddenForSheet = sheet;
                    hubRoot.gameObject.SetActive(!sheet);
                    if (!sheet) RefreshHubUnlock();
                }
                if (!sheet && !Commuting)
                {
                    if (w.ContinuousMining) TickMineReport(dt);
                    TickOffice(dt);
                    if(pendingPromotionReview!=null) OpenPendingPromotion();
                }
            }
            if (OilEndingOpen) TickOilEnding();
            if (WorkshopOpen) TickWorkshop(dt);
            TickResumes(dt);
            if (notebookRoot != null && skillRoot == null) TickNotebook(dt);
            if (skillRoot != null)
            {
                TickSkillZoom(UiTime.Delta);
                TickSkillPan(UiTime.Delta);
                TickSkillAppear(UiTime.Delta);
                TickSkillBuy(UiTime.Delta);
                TickSkillPulse(UiTime.Delta);
                TickSkillHover();
                skillPoll -= dt;
                if (skillPoll <= 0f)
                {
                    skillPoll = 0.1f;
                    RefreshSkillWeb();
                }
            }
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
            MineArt.Lintel(frame);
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
        private static void PlaceStageProgress(Image emblem, Text stage, Text depth, UiKit.Bar bar)
        {
            UiKit.TopLeft(emblem.rectTransform, 12, 12, 44, 44);
            stage.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(stage.rectTransform, 66, 0, 128, StripHeight);
            UiKit.TopLeft(depth.rectTransform, 200, 6, StripBar, 30);
            UiKit.TopLeft(UiKit.BarRect(bar), 200, 38, StripBar, 14);
        }

        private void SetStageDepth(Text depth, double reached)
        {
            depth.color = w.StageCleared ? Theme.Positive : Theme.Bone;
            if (!w.ContinuousMining && w.StageCleared && w.NextStageUnlocked)
            {
                depth.text = NextPost();
                return;
            }
            depth.text = UiFmt.Length(reached) + " / " + UiFmt.Length(w.StageGoalDepth);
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
            PlaceStageProgress(emblem, stage, depth, bar);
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
                const float left = 200 + StripBar + 12;
                hubIncomeLabel.name = "Office crew activity";
                UiKit.TopLeft(hubIncomeLabel.rectTransform, left, 5, StripWidth - left - 12, 28);
                UiKit.TopLeft(hubIncome.rectTransform, left, 33, StripWidth - left - 12, 27);
                hubIncomeLabel.resizeTextForBestFit = true;
                hubIncomeLabel.resizeTextMinSize = 13;
                hubIncomeLabel.resizeTextMaxSize = Theme.F18;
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
            string activity = ColonyText("작업 ", "Working ", "作業 ") + working +
                ColonyText("   운반 ", "   Hauling ", "   運搬 ") + hauling;
            if (w.RecoveringCrew > 0)
                activity += ColonyText("   복귀 중 ", "   Resting ", "   復帰中 ") + w.RecoveringCrew;
            return activity;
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
            string activity = CrewActivity(out int working, out int hauling);
            if (working != reportMining || hauling != reportHauling || w.RecoveringCrew != reportRecovering)
            {
                reportMining = working;
                reportHauling = hauling;
                reportRecovering = w.RecoveringCrew;
                hubIncomeLabel.text = activity;
                observeCrew.SetInteractable(w.Crew.ActiveCount > reportRecovering);
            }
            if (reportWallet != w.Wallet.BalanceCents || reportIncome != w.StageEarnedCents)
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
            pendingPromotionReview=null;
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
            observeCrew = null;
            officeStratum = officeDepth = null;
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
                hubIncome.text = loc.T("stage.shift_income") + "   +" + UiFmt.Money(reportIncome);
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
            if (hubCrewCount != null) hubCrewCount.text = CrewCountText();
            if (hubOil != null)
            {
                hubOil.SetText(loc.T(w.OilPipeInstalled ? "stage.oil_replay" : "stage.oil_install"));
                hubOil.SetIcon(UiKit.Ic(w.OilPipeInstalled ? "play" : "pickaxe"));
            }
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

        // ------------------------------------------------------------------ the web of skills

        private static bool SkillInWeb(UpgradeDef d)
        {
            // A retired skill (player.power: the stage's pickaxe now) is not a tile at all, not a lock that never opens.
            return !d.retired && !PlayerTraining.Replaces(d.id) && d.web != null && d.web.Length >= 2;
        }

        /// <summary>Levels on one tile: a skill of more levels goes on as a chain of tiles, further out on its branch.</summary>
        /// <summary>How many tiles the skill has, including its last partial tile.</summary>
        private static int SkillTiles(UpgradeDef d)
        {
            int levels = d.costs != null ? d.costs.Length : 0;
            return UpgradeService.TierCount(levels);
        }

        /// <summary>Grid spot of one tile of the skill: the first at web, the later ones from webMore.</summary>
        private static Vector2 SkillSpot(UpgradeDef d, int tier)
        {
            if (tier <= 0)
            {
                return new Vector2(d.web[0], d.web[1]);
            }
            return new Vector2(d.webMore[2 * tier - 2], d.webMore[2 * tier - 1]);
        }

        /// <summary>The tile whose levels the skill is on now (the next one to buy, or the last when all are bought).</summary>
        private bool SkillTierCurrent(SkillNode node)
        {
            int level = w.Upgrades.Level(node.Def.id);
            return level >= node.First - 1 && level < node.Last;
        }

        private static bool SkillIsCrew(UpgradeDef d)
        {
            return d.id.StartsWith("crew.", StringComparison.Ordinal);
        }

        private static string SkillGlyph(string id)
        {
            switch (id)
            {
                case "player.range":
                case "crew.range":
                    return "dig_range";
                case "player.backpack":
                case "crew.backpack":
                    return "backpack";
                case "player.moveSpeed":
                case "crew.moveSpeed":
                    return "boot";
                case "player.carry":
                case "crew.carry":
                    return "carry_light";
                case "player.maxStamina":
                    return "dig_power";
                case "player.mineRate":
                    return "dig_speed";
                case "player.power":
                case "crew.power":
                    return "dig_power";
                case "player.dynamite":
                    return "dynamite";
                case "player.dynamiteRadius":
                    return "dig_range";
                case "player.dynamiteInterval":
                    return "speed";
                case "economy.sell":
                    return "sell";
                case "player.haggle":
                    return "sign_sell";
                case "economy.speed":
                    return "speed";
                case "crew.recruit":
                    return "recruit";
                case "crew.slots":
                    return "crew";
                case "crew.talent":
                    return "talent";
                default:
                    return "upgrade";
            }
        }

        private void OpenSkillWeb()
        {
            if (skillRoot != null)
            { return; }
            if (notebookRoot != null) notebookRoot.gameObject.SetActive(false);
            MineAudio.Cue("skills");
            hud.Panels.Close();
            skillRoot = UiKit.Rect("SkillWeb", layer);
            UiKit.Stretch(skillRoot, 0, 0, 0, 0);
            UiKit.OwnCanvas(skillRoot, true);
            CanvasGroup group = skillRoot.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            UiMotion.Alpha(group, 1f, 0.16f, Ease.OutCubic);
            // A click on the empty ground puts the card away.
            Image ground = UiKit.Flat("Ground", skillRoot, Theme.Ink900Solid);
            ground.raycastTarget = true;
            UiKit.Stretch(ground.rectTransform, 0, 0, 0, 0);
            Button groundClick = ground.gameObject.AddComponent<Button>();
            groundClick.transition = Selectable.Transition.None;
            groundClick.onClick.AddListener(() =>
            {
                if (skillCard != null && skillCard.gameObject.activeSelf)
                { StageBack(); }
            });
            MeasureSkillWeb();
            RectTransform viewPort = UiKit.Rect("Workshop viewport", skillRoot);
            UiKit.Stretch(viewPort,0,0,0,0);
            viewPort.gameObject.AddComponent<RectMask2D>().padding = new Vector4(0,0,0,96);
            skillView = UiKit.Rect("View", viewPort);
            UiKit.Place(skillView, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            skillZoom = 1f;
            skillZoomT = -1f;
            MineArt.Shaft(ground.transform);
            MinerPortrait.Place(ground.transform, 0, new Vector2(.164f,.047f), Vector2.zero, 1, 90);
            RectTransform header = StageHeader(skillRoot, ManagementTitle(), out skillMoney);
            skillMoneyShown = skillMoney.text;
            const float keyX = 253f;
            if (w.StageNumber >= 6) BuildCrewSignShop(header, keyX);
            else
            {
                SkillStatusKey(header, true, keyX, loc.T("skill.ready"));
                SkillStatusKey(header, false, keyX+153, loc.T("up.max"));
            }
            UiKit.UiButton fit = UiKit.Button(header, UiKit.Ic("fit"), loc.T("skill.fit"), Theme.F18, ButtonKind.Secondary, FitSkills);
            SkillFitRect = fit.Rt;
            UiKit.Place(fit.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-220,-11),new Vector2(160,48));
            UiKit.UiButton centre = UiKit.Button(header, UiKit.Ic("pickaxe"), loc.T("skill.home"), Theme.F18, ButtonKind.Secondary, CentreSkills);
            UiKit.Place(centre.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-74,-11),new Vector2(136,48));
            skillClose = UiKit.IconButton(header, UiKit.Ic("close"), 48f, ButtonKind.Secondary, () =>
            {
                CloseSkillWeb();
                MineAudio.Cue("back");
            });
            UiKit.Place(skillClose.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-14,-11),new Vector2(48,48));
            skillField = UiKit.Rect("Field", skillView);
            UiKit.Place(skillField, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            BuildSkillNodes();
            BuildSkillCard();
            // Drag anywhere (a tile too: a drag is not a click) to move the web, the wheel to scale it about the pointer.
            SkillPanZoom pan = skillRoot.gameObject.AddComponent<SkillPanZoom>();
            pan.Drag = PanSkillWeb;
            pan.Wheel = ZoomSkillWeb;
            skillPoll = 0f;
            RefreshSkillWeb();
            FitSkills();
        }

        private static void SkillStatusKey(Transform header, bool buy, float x, string label)
        {
            Image pin = UiKit.Flat("Key", header, Color.white);
            pin.sprite = MineArt.SkillPin(buy,!buy);
            pin.raycastTarget = false;
            UiKit.TopLeft(pin.rectTransform,x,21,28,28);
            var caption = UiKit.Line(header,label,Theme.F18,Theme.Bone,TextAnchor.MiddleLeft);
            UiKit.TopLeft(caption.rectTransform,x+35,12,112,46);
        }

        private void CentreSkills()
        {
            if (skillNodes == null || skillNodes.Length == 0) return;
            CloseSkillCard();
            skillZoomT = skillPanT = -1f;
            SetSkillView(new Vector2(0,-26) - skillNodes[0].Centre, 1f);
        }

        private void FitSkills()
        {
            if (skillNodes == null || skillNodes.Length == 0) return;
            CloseSkillCard();
            Vector2 lo = skillNodes[0].Centre, hi = lo;
            foreach (SkillNode node in skillNodes)
            {
                if (node.Reveal == 0) continue;
                lo = Vector2.Min(lo,node.Centre);
                hi = Vector2.Max(hi,node.Centre);
            }
            Vector2 room = skillRoot.rect.size - new Vector2(168,184);
            Vector2 extent = hi-lo+new Vector2(208,216);
            float z = Mathf.Min(1f,Mathf.Min(room.x/extent.x,room.y/extent.y));
            skillZoomT = skillPanT = -1f;
            SetSkillView(new Vector2(0,-26) - (lo+hi)*(.5f*z),z);
        }

        private void CloseSkillWeb()
        {
            signShop = null;
            if (skillRoot == null)
            { return; }
            UnityEngine.Object.Destroy(skillRoot.gameObject);
            skillRoot = null;
            skillView = null;
            skillNodes = null;
            skillNeedLines = null;
            skillCard = null;
            skillCardNode = null;
            SkillFitRect = null;
            if (notebookRoot != null) { notebookRoot.gameObject.SetActive(true); RefreshNotebook(); }
            RefreshHubUnlock();
        }

        private int SkillIndexOf(string id)
        {
            for (int i = 0; i < skillNodes.Length; i++)
            {
                if (skillNodes[i] != null && skillNodes[i].Def.id == id)
                { return i; }
            }
            return -1;
        }

        private void MeasureSkillWeb()
        {
            UpgradeDef[] defs = w.Defs.Upgrades;
            int count = 0;
            float minX = 0f;
            float maxX = 0f;
            float minY = 0f;
            float maxY = 0f;
            for (int i = 0; i < defs.Length; i++)
            {
                if (!SkillInWeb(defs[i]))
                { continue; }
                int tiles = SkillTiles(defs[i]);
                for (int t = 0; t < tiles; t++)
                {
                    Vector2 p = SkillSpot(defs[i], t);
                    if (count == 0 || p.x < minX)
                    {
                        minX = p.x;
                    }
                    if (count == 0 || p.x > maxX)
                    {
                        maxX = p.x;
                    }
                    if (count == 0 || p.y < minY)
                    {
                        minY = p.y;
                    }
                    if (count == 0 || p.y > maxY)
                    {
                        maxY = p.y;
                    }
                    count++;
                }
            }
            skillMid = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            skillCount = count;

        }

        private void BuildSkillNodes()
        {
            UpgradeDef[] defs = w.Defs.Upgrades;
            skillNodes = new SkillNode[skillCount];
            int n = 0;
            for (int i = 0; i < defs.Length; i++)
            {
                UpgradeDef d = defs[i];
                if (!SkillInWeb(d))
                { continue; }
                Sprite glyph = UiKit.Ic(SkillGlyph(d.id));
                if (glyph == null)
                {
                    // A glyph newer than the icon catalog (Setup Prototype adds it): the family's plain sign meanwhile.
                    glyph = UiKit.Ic(d.id.EndsWith(".carry", StringComparison.Ordinal) ? "backpack" : "upgrade");
                }
                int tiles = SkillTiles(d);
                int levels = d.costs != null ? d.costs.Length : 0;
                for (int t = 0; t < tiles; t++)
                {
                    SkillNode node = new SkillNode();
                    node.Def = d;
                    node.Tier = t;
                    node.First = UpgradeService.FirstLevelOfTier(t);
                    node.Last = Math.Min(levels, UpgradeService.FirstLevelOfTier(t + 1) - 1);
                    node.Glyph = glyph;
                    Vector2 p = SkillSpot(d, t);
                    node.Centre = Vector2.Scale(p - skillMid, new Vector2(SkillSpacing.x, -SkillSpacing.y));
                    skillNodes[n++] = node;
                }
            }
            RectTransform lines = UiKit.Rect("Links", skillField);
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode node = skillNodes[i];
                UpgradeDef d = node.Def;
                // A later tile hangs from the one before it (the node just before it in the list); the first from its parents.
                string[] from = node.Tier > 0 ? null : d.from;
                int links = node.Tier > 0 ? 1 : 0;
                for (int k = 0; from != null && k < from.Length; k++)
                {
                    links += SkillIndexOf(from[k]) >= 0 ? 1 : 0;
                }
                node.Links = new int[links];
                node.Rails = new SkillRail[links];
                int at = 0;
                for (int k = 0; k < links; k++)
                {
                    int j = node.Tier > 0 ? i - 1 : SkillIndexOf(from[k]);
                    if (j < 0)
                    { continue; }
                    node.Links[at] = j;
                    node.Rails[at++] = SkillRail.Create(lines, skillNodes[j].Centre, node.Centre, false);
                }
            }
            BuildNeedLines(lines);
            for (int i = 0; i < skillNodes.Length; i++)
            {
                MakeSkillNode(skillNodes[i]);
            }
        }

        /// <summary>The need lines of close pairs (SkillNeedReach grid steps), under the tiles like the links. Counted, then made.</summary>
        private void BuildNeedLines(RectTransform lines)
        {
            int count = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    skillNeedLines = new SkillNeedLine[count];
                    count = 0;
                }
                for (int i = 0; i < skillNodes.Length; i++)
                {
                    SkillNode node = skillNodes[i];
                    SkillNeed[] needs = node.Def.needs;
                    for (int k = 0; needs != null && k < needs.Length; k++)
                    {
                        SkillNeed n = needs[k];
                        if (n == null || n.tier != node.Tier)
                        { continue; }
                        int j = SkillTileOf(n.id, n.level);
                        if (j < 0)
                        { continue; }
                        Vector2 v = node.Centre - skillNodes[j].Centre;
                        if (new Vector2(v.x / SkillSpacing.x, v.y / SkillSpacing.y).magnitude > SkillNeedReach)
                        { continue; }
                        if (pass == 1)
                        {
                            SkillNeedLine line = new SkillNeedLine();
                            line.From = j;
                            line.To = i;
                            line.Id = n.id;
                            line.Level = n.level;
                            line.Line = SkillRail.Create(lines, skillNodes[j].Centre, node.Centre, true);
                            skillNeedLines[count] = line;
                        }
                        count++;
                    }
                }
            }
        }

        /// <summary>The tile that sells this level of a skill (its last tile past the end); -1 when the skill has no tile.</summary>
        private int SkillTileOf(string id, int level)
        {
            int last = -1;
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode t = skillNodes[i];
                if (t.Def.id != id)
                { continue; }
                last = i;
                if (level >= t.First && level <= t.Last)
                { return i; }
            }
            return last;
        }

        /// <summary>
        /// What this tile waits for besides money: on the tile the skill is on, the first unmet condition of its next level;
        /// on a later tile, that tile's own need (so a lock ahead already names what will open it). False: nothing.
        /// </summary>
        private bool SkillTileWaits(SkillNode node, out string id, out int level)
        {
            id = null;
            level = 0;
            int owned = w.Upgrades.Level(node.Def.id);
            if (owned >= node.Last)
            { return false; }
            if (owned >= node.First - 1)
            {
                if (!w.Upgrades.FirstUnmet(node.Def, out id, out level))
                { return false; }
                if (!PlayerTraining.Replaces(id) && level <= 1 && node.Def.from != null && Array.IndexOf(node.Def.from, id) >= 0)
                {
                    id = null;
                    level = 0;
                    return false;
                }
                return true;
            }
            SkillNeed[] needs = node.Def.needs;
            for (int k = 0; needs != null && k < needs.Length; k++)
            {
                SkillNeed n = needs[k];
                if (n == null || n.tier != node.Tier || w.Upgrades.Level(n.id) >= n.level)
                { continue; }
                id = n.id;
                level = n.level;
                return true;
            }
            return false;
        }

        /// <summary>Flashes the tile that holds what this one waits for (the last shown tile of that skill when it is further on).</summary>
        private int PulseNeed(SkillNode node)
        {
            string id;
            int level;
            if (!SkillTileWaits(node, out id, out level))
            { return -1; }
            int j = SkillTileOf(id, level);
            while (j > 0 && skillNodes[j].Reveal <= 0 && skillNodes[j - 1].Def == skillNodes[j].Def)
            {
                j--;
            }
            if (j < 0 || skillNodes[j].Reveal <= 0)
            { return -1; }
            skillNodes[j].PulseT = 0f;
            return j;
        }

        /// <summary>A click asks "what opens this?": the key flashes, and when it is off screen the view glides to it first.</summary>
        private void ShowNeedOf(SkillNode node)
        {
            int j = PulseNeed(node);
            if (j < 0 || skillView == null)
            { return; }
            Vector2 at = skillView.anchoredPosition + skillNodes[j].Centre * skillZoom;
            Vector2 half = skillRoot.rect.size * 0.5f - new Vector2(SkillTile, SkillTile) * skillZoom;
            if (Mathf.Abs(at.x) <= half.x && Mathf.Abs(at.y) <= half.y)
            { return; }
            Vector2 to = skillView.anchoredPosition - at;
            if (DeviceSettings.ReduceMotion)
            {
                SetSkillView(to, skillZoom);
                return;
            }
            skillZoomT = -1f;
            skillPanFrom = skillView.anchoredPosition;
            skillPanTo = to;
            skillPanT = 0f;
        }

        private void TickSkillPan(float dt)
        {
            if (skillPanT < 0f || skillView == null)
            { return; }
            skillPanT += dt;
            float u = Mathf.Clamp01(skillPanT / SkillPanTime);
            float e = 1f - (1f - u) * (1f - u) * (1f - u);
            if (u >= 1f)
            {
                skillPanT = -1f;
            }
            SetSkillView(Vector2.Lerp(skillPanFrom, skillPanTo, e), skillZoom);
        }

        /// <summary>The flash: the rim and the face run up to the rim's yellow and back once (colour only, no motion).</summary>
        private void TickSkillPulse(float dt)
        {
            if (skillNodes == null)
            { return; }
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode node = skillNodes[i];
                if (node.PulseT < 0f)
                { continue; }
                float t = node.PulseT + dt;
                if (t >= SkillPulseTime)
                {
                    node.PulseT = -1f;
                    node.Rim.color = SkillTrack;
                    ShowSkillFace(node);
                    continue;
                }
                node.PulseT = t;
                float u = Mathf.Sin(t / SkillPulseTime * Mathf.PI);
                node.Rim.color = Color.Lerp(SkillTrack, SkillRimColor, u);
                ShowSkillFace(node);
                node.Face.color = Color.Lerp(node.Face.color, SkillRimColor, 0.45f * u);
            }
        }

        private void MakeSkillNode(SkillNode node)
        {
            node.Button = UiKit.Blank(skillField, ButtonKind.Secondary, () => OnSkillNode(node));
            UiKit.ClearHit(node.Button);
            RectTransform rt = node.Button.Rt;
            UiKit.Center(rt, node.Centre.x, node.Centre.y, SkillTile, SkillTile);
            node.Mount = UiKit.Flat("Setting", rt, Color.white);
            node.Mount.sprite = MineArt.Socket(false);
            node.Mount.raycastTarget = false;
            node.Pocket = node.Mount.rectTransform;
            UiKit.Stretch(node.Pocket, -8,-8,-8,-8);
            // The rim, then the face over it; the button's own fill (hover, press) is covered, the tile draws its state.
            // The rim: a dark track the tile's shape, the saved-up share of the price sweeping round it in yellow
            // (clockwise from the top); a closed ring is a skill that can be bought. The face sits 4 px inside it.
            node.Rim = UiKit.Control("Track", rt, SkillTrack);
            node.Rim.raycastTarget = false;
            UiKit.Stretch(node.Rim.rectTransform, 0, 0, 0, 0);
            node.Rim.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            // Measured along the edge, not by angle: half full is half way round the square.
            node.Bars = new RectTransform[5];
            for (int b = 0; b < 5; b++)
            {
                Image bar = UiKit.Flat("Saved", node.Rim.rectTransform, SkillRimColor);
                bar.raycastTarget = false;
                node.Bars[b] = bar.rectTransform;
                Vector2 pivot = b == 0 ? new Vector2(0f, 1f) : BarAnchor[b];
                UiKit.Place(node.Bars[b], BarAnchor[b], BarAnchor[b], pivot, Vector2.zero, Vector2.zero);
            }
            node.Face = UiKit.Control("Face", rt, SkillDark);
            node.Face.raycastTarget = false;
            UiKit.Stretch(node.Face.rectTransform, SkillRim, SkillRim, SkillRim, SkillRim);
            node.Icon = UiKit.Icon(rt, node.Glyph, 64f, Color.white);
            UiKit.Center(node.Icon.rectTransform,0,-3,64,64);
            // A dark backing keeps diagonal links out of the strokes of the skill name.
            Image caption = UiKit.Control("Caption", rt, Theme.Ink900Solid);
            caption.raycastTarget = false;
            node.Caption = caption.rectTransform;
            string name = loc.T(node.Def.nameKey);
            if (node.Tier > 0) name += " " + TierNumeral[Mathf.Min(node.Tier,TierNumeral.Length - 1)];
            node.Legend = UiKit.Line(node.Caption, name, Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.Stretch(node.Legend.rectTransform,0,0,0,0);
            node.CaptionWidth = Mathf.Ceil(node.Legend.preferredWidth)+16f;
            UiKit.Center(node.Caption, 0, -79, node.CaptionWidth, 30);
            node.BadgeBack = UiKit.Flat("BadgeBack", rt, Theme.Ink900Solid);
            node.BadgeBack.sprite = MineArt.SkillPin(false,false);
            node.BadgeBack.raycastTarget = false;
            UiKit.Place(node.BadgeBack.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-6f, 6f), new Vector2(36f, 36f));
            Sprite hat = UiKit.Ic("helmet");
            node.Badge = UiKit.Icon(rt, hat != null ? hat : UiKit.Ic("miner"), Theme.IconInline, Color.white);
            UiKit.Place(node.Badge.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-6f, 6f), new Vector2(26f, 26f));
            node.Level = UiKit.Line(rt, "", Theme.F18, Theme.Bone, TextAnchor.UpperLeft);
            node.Level.horizontalOverflow = HorizontalWrapMode.Overflow;
            node.Level.raycastTarget = false;
            UiKit.TopLeft(node.Level.rectTransform, 11, 6, 60, 24);
            // Bottom left: the glyph of the skill this tile waits for and the level it needs (hidden while it waits for none).
            node.NeedIcon = UiKit.Icon(rt, node.Glyph, 18f, UiKit.MutedIcon);
            node.NeedIcon.raycastTarget = false;
            UiKit.Place(node.NeedIcon.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(15f, 14f), new Vector2(18f, 18f));
            node.NeedLevel = UiKit.Lift(UiKit.Line(rt, "", Theme.F13, UiKit.MutedInk, TextAnchor.MiddleLeft));
            node.NeedLevel.horizontalOverflow = HorizontalWrapMode.Overflow;
            node.NeedLevel.raycastTarget = false;
            UiKit.Place(node.NeedLevel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(26f, 14f), new Vector2(28f, 16f));
            node.NeedIcon.gameObject.SetActive(false);
            node.NeedLevel.gameObject.SetActive(false);
            Sprite needHat = UiKit.Ic("helmet");
            node.NeedCrew = UiKit.Icon(rt, needHat != null ? needHat : UiKit.Ic("miner"), 12f, UiKit.MutedIcon);
            node.NeedCrew.raycastTarget = false;
            UiKit.Place(node.NeedCrew.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(23f, 22f), new Vector2(12f, 12f));
            node.NeedCrew.gameObject.SetActive(false);
            node.Check = UiKit.Flat("Skill status", rt, Color.white);
            node.Check.raycastTarget = false;
            UiKit.Place(node.Check.rectTransform, Vector2.one, Vector2.one, new Vector2(.5f,.5f), Vector2.zero,
                new Vector2(SkillCheckSize, SkillCheckSize));
            node.Check.gameObject.SetActive(false);
            rt.gameObject.SetActive(false);
        }

        private void BuildSkillCard()
        {
            skillCard = UiKit.Rect("Card", skillRoot);
            Image bg = MineArt.Frame(skillCard, MineArt.Paint(0x25232c), true);
            bg.raycastTarget = true;
            UiKit.Stretch(bg.rectTransform, 0, 0, 0, 0);
            skillCardTitle = UiKit.Bold(skillCard, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            skillCardTitle.raycastTarget = false;
            UiKit.TopStrip(skillCardTitle.rectTransform, Theme.S12, Theme.S12, Theme.S12, 26f);
            skillCardEffect = UiKit.Line(skillCard, "", Theme.F18, Theme.Mid, TextAnchor.MiddleCenter);
            skillCardEffect.supportRichText = true;
            skillCardEffect.raycastTarget = false;
            skillCardEffect.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(skillCardEffect.rectTransform, Theme.S12, Theme.S12, 46f, 30f);
            skillCardPrice = UiKit.Line(skillCard, "", Theme.F18, Theme.Mid, TextAnchor.MiddleCenter);
            skillCardPrice.raycastTarget = false;
            skillCardPrice.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(skillCardPrice.rectTransform, Theme.S12, Theme.S12, 80f, 26f);
            skillCardPrice.gameObject.SetActive(false);
            skillCardTall = false;
            // The price is the button, as wide as the card.
            skillCardBuy = UiKit.Button(skillCard, UiKit.Ic("coin"), "", Theme.F18, ButtonKind.Primary, BuySkill);
            UiKit.BottomStrip(skillCardBuy.Rt, Theme.S12, Theme.S12, Theme.S12, 44f);
            skillCard.gameObject.SetActive(false);
        }

        private void OnSkillNode(SkillNode node)
        {
            if (node.Reveal != 2)
            {
                CloseSkillCard();
                node.Button.Shake();
                ShowNeedOf(node);
                return;
            }
            if (skillCardNode == node && skillCard.gameObject.activeSelf)
            {
                // The pointer already opened it: the click keeps it; a second click puts it away.
                if (skillCardPinned)
                {
                    StageBack();
                    return;
                }
                skillCardPinned = true;
                ShowSkillFace(node);
                ShowNeedOf(node);
                return;
            }
            ShowSkillCardFor(node);
            skillCardPinned = true;
            ShowSkillFace(node);
            ShowNeedOf(node);
        }

        /// <summary>The card over this tile (pointing at a tile is enough; a click keeps it there).</summary>
        private void ShowSkillCardFor(SkillNode node)
        {
            ClearSkillPin();
            skillCardNode = node;
            skillCard.gameObject.SetActive(true);
            skillCard.SetAsLastSibling();
            PlaceSkillCard();
            skillCard.localScale = new Vector3(0.92f, 0.92f, 1f);
            UiMotion.Scale(skillCard, 1f, 0.12f, Ease.OutCubic);
            WriteSkillCard();
            // Another skill on the card: its price button is that skill's at once, not a fade from the last one's state.
            skillCardBuy.Snap();
        }

        /// <summary>A locked card takes one more row: the price, dim. The card is placed again when its height changes.</summary>
        private void SetSkillCardTall(bool tall, string price)
        {
            skillCardPrice.text = price;
            if (tall == skillCardTall)
            { return; }
            skillCardTall = tall;
            skillCardPrice.gameObject.SetActive(tall);
            PlaceSkillCard();
        }

        /// <summary>
        /// Right above the open card's tile as the view shows it now; under it when the top of the screen is in the way.
        /// The card keeps its size whatever the zoom.
        /// </summary>
        private void PlaceSkillCard()
        {
            SkillNode node = skillCardNode;
            if (node == null || skillCard == null)
            { return; }
            Vector2 at = skillView.anchoredPosition + node.Centre * skillZoom;
            float high = SkillCardHeight + (skillCardTall ? SkillCardPriceRow : 0f);
            float gap = (SkillTile * .5f + 12) * skillZoom + Theme.S8 + high * .5f;
            float halfHigh = skillRoot.rect.height * 0.5f;
            bool above = at.y + gap + high * 0.5f < halfHigh - 96;
            if (!above && node.Caption.gameObject.activeSelf) gap += 32 * Mathf.Max(1f,skillZoom);
            float y = Mathf.Clamp(at.y + (above ? gap : -gap), -halfHigh + high*.5f + 8, halfHigh - high*.5f - 96);
            float halfWide = skillRoot.rect.width * 0.5f - SkillCardWidth * 0.5f - Theme.S8;
            float x = Mathf.Clamp(at.x, -halfWide, halfWide);
            UiKit.Place(skillCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(SkillCardWidth, high));
        }

        private const float SkillZoomMin = 0.35f;
        private const float SkillZoomMax = 2f;
        /// <summary>One wheel notch scales the web by this much.</summary>
        private const float SkillZoomStep = 1.15f;

        /// <summary>A drag moved the pointer by this much (screen pixels).</summary>
        private void PanSkillWeb(Vector2 screenDelta)
        {
            if (skillView == null)
            { return; }
            float k = skillRoot.lossyScale.x > 0f ? 1f / skillRoot.lossyScale.x : 1f;
            Vector2 d = screenDelta * k;
            // A drag during a wheel step moves the step's anchor with it, so the two add up.
            skillZoomAnchor += d;
            skillZoomPosFrom += d;
            SetSkillView(skillView.anchoredPosition + d, skillZoom);
        }

        /// <summary>The wheel turned over the web: scale about the point under the pointer.</summary>
        private void ZoomSkillWeb(Vector2 screen, float notches)
        {
            if (skillView == null || notches == 0f)
            { return; }
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(skillRoot, screen, null, out local))
            { return; }
            local -= skillRoot.rect.center;
            // Steps add up: a second notch while the first is still running aims from where the first was going.
            float aim = skillZoomT >= 0f ? skillZoomTo : skillZoom;
            float zoom = Mathf.Clamp(aim * Mathf.Pow(SkillZoomStep, Mathf.Sign(notches)), Mathf.Min(SkillZoomMin, skillZoom), SkillZoomMax);
            if (zoom == aim)
            { return; }
            MineAudio.Cue("toggle");
            skillZoomFrom = skillZoom;
            skillZoomTo = zoom;
            skillZoomAnchor = local;
            skillZoomPosFrom = skillView.anchoredPosition;
            skillZoomT = 0f;
        }

        /// <summary>The running wheel step: the point under the pointer stays put while the scale eases to its target.</summary>
        private void TickSkillZoom(float dt)
        {
            if (skillZoomT < 0f || skillView == null)
            { return; }
            skillZoomT += dt;
            float u = Mathf.Clamp01(skillZoomT / SkillZoomTime);
            float e = 1f - (1f - u) * (1f - u) * (1f - u);
            float zoom = Mathf.Lerp(skillZoomFrom, skillZoomTo, e);
            Vector2 pos = skillZoomAnchor - (skillZoomAnchor - skillZoomPosFrom) * (zoom / skillZoomFrom);
            if (u >= 1f)
            {
                skillZoomT = -1f;
            }
            SetSkillView(pos, zoom);
        }

        /// <summary>Moves and scales the view, keeping at least a strip of the web on the screen.</summary>
        private void SetSkillView(Vector2 pos, float zoom)
        {
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < skillNodes.Length; i++)
            {
                if (skillNodes[i].Reveal <= 0) continue;
                Vector2 c = skillNodes[i].Centre;
                minX = Mathf.Min(minX, c.x);
                maxX = Mathf.Max(maxX, c.x);
                minY = Mathf.Min(minY, c.y);
                maxY = Mathf.Max(maxY, c.y);
            }
            Vector2 half = skillRoot.rect.size * 0.5f;
            const float keep = 160f;
            pos.x = Mathf.Clamp(pos.x, -half.x + keep - maxX * zoom, half.x - keep - minX * zoom);
            pos.y = Mathf.Clamp(pos.y, -half.y + keep - maxY * zoom, half.y - keep - minY * zoom);
            bool changed = skillZoom != zoom;
            skillZoom = zoom;
            if (changed)
            {
                foreach (SkillNode tile in skillNodes)
                    if (tile.Reveal > 0) SizeSkillText(tile);
                WriteSkillCard();
            }
            skillView.anchoredPosition = pos;
            skillView.localScale = new Vector3(zoom, zoom, 1f);
            PlaceSkillCard();
        }

        // Keep captions at the native font scale in the medium overview. Long
        // translations that no longer fit are still available on the hover card.
        private void SizeSkillText(SkillNode node)
        {
            bool detail = skillZoom >= SkillDetailZoom;
            node.Level.enabled = detail;
            node.NeedLevel.enabled = detail;
            float scale = Mathf.Min(1f,skillZoom);
            float room = SkillSpacing.x * scale - 8f;
            int size = node.CaptionWidth <= room ? Theme.F18 : Theme.F15;
            if (node.Legend.fontSize != size)
            {
                node.Legend.fontSize = size;
                node.Legend.font = MineArt.Typeface(size);
                float width = size == Theme.F18 ? node.CaptionWidth : Mathf.Ceil(node.Legend.preferredWidth)+12f;
                node.Caption.sizeDelta = new Vector2(width,30);
            }
            bool show = node.Reveal == 2 && skillZoom >= SkillLabelZoom && node.Caption.sizeDelta.x <= room;
            node.Caption.gameObject.SetActive(show);
            if (!show) return;
            node.Caption.localScale = Vector3.one / scale;
            node.Caption.anchoredPosition = new Vector2(0, -64f - 15f/scale);
        }

        private void CloseSkillCard()
        {
            if (skillCard != null)
            {
                skillCard.gameObject.SetActive(false);
            }
            ClearSkillPin();
            skillCardNode = null;
        }

        private void ClearSkillPin()
        {
            if (!skillCardPinned) return;
            skillCardPinned = false;
            if (skillCardNode != null) ShowSkillFace(skillCardNode);
        }

        /// <summary>The chain's later tiles carry a numeral after the name: II for levels 6-10, III, IV.</summary>
        private static readonly string[] TierNumeral = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI" };

        private void BuySkill()
        {
            SkillNode node = skillCardNode;
            if (node == null)
            { return; }
            if (!SkillTierCurrent(node) || !w.Upgrades.TryBuy(node.Def.id))
            {
                skillCardBuy.Shake();
                return;
            }
            MineAudio.Cue("upgrade");
            w.NoteIntervention(InterventionKind.Upgrade);
            if (host is GameBootstrap boot) boot.SaveGame(true);
            RefreshSkillWeb();
            WriteSkillCard();
            node.BuyT = 0f;
        }

        /// <summary>The bought tile's bounce: scale 1 -> 1.08 -> 0.97 -> 1.02 -> 0.99 -> 1, at these seconds.</summary>
        private static readonly float[] BuyBeat = { 0f, 0.08f, 0.18f, 0.28f, 0.37f, 0.45f };
        private static readonly float[] BuyScale = { 1f, 1.08f, 0.97f, 1.02f, 0.99f, 1f };
        /// <summary>The tilt left and right while it bounces: degrees at the start, one swing in this many seconds.</summary>
        private const float BuyTilt = 2.5f;
        private const float BuySwing = 0.15f;

        /// <summary>Plays the bounce of every tile just bought (unscaled time: the same at any game speed).</summary>
        private void TickSkillBuy(float dt)
        {
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode node = skillNodes[i];
                if (node.BuyT < 0f)
                { continue; }
                float t = node.BuyT + dt;
                RectTransform rt = node.Button.Rt;
                float end = BuyBeat[BuyBeat.Length - 1];
                if (t >= end || node.AppearT >= 0f)
                {
                    node.BuyT = -1f;
                    if (node.AppearT < 0f)
                    {
                        rt.localScale = Vector3.one;
                        rt.localRotation = Quaternion.identity;
                    }
                    continue;
                }
                node.BuyT = t;
                int k = 1;
                while (k < BuyBeat.Length - 1 && t > BuyBeat[k])
                {
                    k++;
                }
                float u = Mathf.SmoothStep(0f, 1f, (t - BuyBeat[k - 1]) / (BuyBeat[k] - BuyBeat[k - 1]));
                float scale = Mathf.Lerp(BuyScale[k - 1], BuyScale[k], u);
                float angle = BuyTilt * Mathf.Sin(t / BuySwing * 2f * Mathf.PI) * (1f - t / end);
                rt.localScale = new Vector3(scale, scale, 1f);
                rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        /// <summary>What a level is worth, as the player reads it on the card ("30 cm", "7 kg", "x1.15", "2").</summary>
        private string SkillValue(UpgradeDef d, int level)
        {
            float v = d.values[Mathf.Clamp(level, 0, d.values.Length - 1)];
            switch (d.id)
            {
                case "player.maxStamina": return UiFmt.Stamina(w.EquippedStamina(v));
                case "player.mineRate": v = w.EquippedRate(v); break;
                case "player.carry":
                case "crew.carry":
                    if (w.ContinuousMining) return "+" + GameWorld.HaulPercent(v) + "%";
                    v = w.EquippedDrain(v, d.id == "player.carry");
                    break;
                case "player.dynamiteInterval": v = w.EquippedInterval(v); break;
                case "player.dynamiteRadius": v = w.EquippedRadius(v); break;
                case "crew.slots": v = w.DrawLimit(0,(int)v); break;
            }
            switch (d.unit)
            {
                case "range":
                {
                    bool player = d.id == "player.range";
                    return w.DigDiameterCm(w.BonusRange(level, player), player).ToString(CultureInfo.InvariantCulture) + " cm";
                }
                case "grams":
                    long grams = w.EquippedCapacity((long)v, d.id == "player.backpack") * Math.Max(1, w.Stage.valueDivisor);
                    return UiFmt.PackLimit(grams);
                case "speed":
                    if (d.id == "player.moveSpeed") v = w.EquippedWalk(v * w.MovementSpeedFactor);
                    return v.ToString("0.0#", CultureInfo.InvariantCulture) + " m/s";
                case "permille":
                    return "x" + (v / 1000f).ToString("0.0#", CultureInfo.InvariantCulture);
                case "rate":
                    return v.ToString("0.0#", CultureInfo.InvariantCulture) + "/s";
                case "persec":
                    return v.ToString("0.0#", CultureInfo.InvariantCulture) + "/s";
                case "times":
                    return "×" + ((int)v).ToString(CultureInfo.InvariantCulture);
                case "radius":
                    return Mathf.RoundToInt(v * 100f).ToString(CultureInfo.InvariantCulture) + " cm";
                case "seconds":
                    return v.ToString("0.##", CultureInfo.InvariantCulture) + " s";
                default:
                    return ((int)v).ToString(CultureInfo.InvariantCulture);
            }
        }

        private void WriteSkillCard()
        {
            SkillNode node = skillCardNode;
            if (node == null || skillCard == null)
            { return; }
            UpgradeDef d = node.Def;
            int owned = w.Upgrades.Level(d.id);
            // The last tile of a chain shows what is owned, even past the sale cap (an old save keeps its levels).
            int level = SkillLastTile(node) ? owned : Mathf.Min(owned, node.Last);
            bool maxed = level >= node.Last;
            bool unlock = d.unit == "unlock";
            skillCardTitle.text = node.Legend.text + (skillZoom < SkillDetailZoom && node.Level.text.Length > 0 ? "  " + node.Level.text : "");
            string value = unlock ? "" : (maxed ? SkillValue(d, level) : SkillValue(d, level) + " → " + SkillValue(d, level + 1));
            // The line says what changes and nothing else; the number is the bold part.
            skillCardEffect.text = loc.F("fx." + d.id, "<b><color=#F1EEE6>" + value + "</color></b>");
            if (maxed)
            {
                SetSkillCardTall(false, "");
                skillCardBuy.SetIcon(UiKit.Ic("check"));
                skillCardBuy.SetText(loc.T("up.max"));
                skillCardBuy.SetKind(ButtonKind.Secondary);
                skillCardBuy.SetInteractable(false);
                return;
            }
            string needId;
            int needLevel;
            if (w.Upgrades.FirstUnmet(d, out needId, out needLevel))
            {
                // Waits for another skill: the lock names it and its level; the price stays in view, dim, on a row of
                // its own (a goal is its condition and its price).
                UpgradeDef req = w.Defs.GetUpgrade(needId);
                skillCardBuy.SetIcon(UiKit.Ic("lock"));
                // How far along, as "8/13": the wait reads as progress, not as a wall.
                string have = Mathf.Min(w.Upgrades.Level(needId), needLevel).ToString(CultureInfo.InvariantCulture) + "/" + needLevel.ToString(CultureInfo.InvariantCulture);
                skillCardBuy.SetText(req != null ? loc.F("skill.need", loc.T(req.nameKey), have) : "");
                skillCardBuy.SetKind(ButtonKind.Secondary);
                skillCardBuy.SetInteractable(false);
                long price = w.Upgrades.NextCost(d);
                SetSkillCardTall(price >= 0, price >= 0 ? UiFmt.Money(price) : "");
                return;
            }
            if (!w.Upgrades.ForSale(d))
            {
                bool noEffect = w.Upgrades.EffectLocked(d);
                SetSkillCardTall(false, "");
                skillCardBuy.SetIcon(UiKit.Ic("lock"));
                skillCardBuy.SetText(loc.T(noEffect ? "skill.no_effect" : "up.locked"));
                skillCardBuy.SetKind(ButtonKind.Secondary);
                skillCardBuy.SetInteractable(false);
                return;
            }
            long cost = w.Upgrades.NextCost(d);
            bool can = w.Wallet.CanAfford(cost);
            string balance = can ? ColonyText("강화 후  ","After  ","強化後  ") + UiFmt.Money(w.Wallet.BalanceCents-cost)
                : UiFmt.Money(cost-w.Wallet.BalanceCents) + ColonyText(" 부족"," short"," 不足");
            SetSkillCardTall(true, balance);
            skillCardBuy.SetIcon(UiKit.Ic("coin"));
            skillCardBuy.SetText(loc.F("up.buy_unlock",UiFmt.Money(cost)));
            skillCardBuy.SetKind(can ? ButtonKind.Primary : ButtonKind.Secondary);
            skillCardBuy.SetInteractable(can);
        }

        private void RefreshSkillWeb()
        {
            if (skillNodes == null)
            { return; }
            signShop?.SetInteractable(!w.SignOwned && w.CanBuySign);
            string money = UiFmt.Money(w.Wallet.BalanceCents);
            if (money != skillMoneyShown)
            {
                skillMoneyShown = money;
                skillMoney.text = money;
                WriteSkillCard();
            }
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode t = skillNodes[i];
                int lv = w.Upgrades.Level(t.Def.id);
                t.Owned = lv >= t.First;
                t.Done = lv >= t.Last;
            }
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode node = skillNodes[i];
                // On show: owned, the first one, or hanging from an owned one. One step further: a lock. Beyond: nothing yet.
                int reveal = node.Owned || node.Links.Length == 0 ? 2 : 0;
                for (int k = 0; k < node.Links.Length && reveal != 2; k++)
                {
                    SkillNode from = skillNodes[node.Links[k]];
                    // The next tile of a chain opens when the one before it is full.
                    if (node.Tier > 0 ? from.Done : from.Owned)
                    {
                        reveal = 2;
                    }
                    else if (SkillOpened(from) && !SkillHeldBack(from))
                    {
                        reveal = 1;
                    }
                }
                // Not bought yet and its next level would change nothing in this mine (crew.power with no ground harder
                // than the crew): no tile until it would help, rather than a lock the player cannot explain.
                if (!node.Owned && w.Upgrades.EffectLocked(node.Def))
                {
                    reveal = 0;
                }
                // Waiting for a level of another skill: not there at all. It comes out by itself (the tile's pop, its
                // line running out) the moment that level is owned, instead of standing as a lock with a faint line.
                string waitId;
                int waitLevel;
                if (reveal != 0 && !node.Owned && SkillTileWaits(node, out waitId, out waitLevel))
                {
                    reveal = PlayerTraining.Replaces(waitId) ? 1 : 0;
                }
                ShowSkillNode(node, reveal);
                ShowSkillFill(node);
            }
            ShowNeedLines();
        }

        /// <summary>
        /// Each need line while both its tiles are shown: faint until the needed level is owned, the link colour then,
        /// stepped back with the waiting tile once that tile is full. Written only when its state changes.
        /// </summary>
        private void ShowNeedLines()
        {
            for (int i = 0; skillNeedLines != null && i < skillNeedLines.Length; i++)
            {
                SkillNeedLine line = skillNeedLines[i];
                SkillNode to = skillNodes[line.To];
                int shown = 0;
                if (to.Reveal > 0 && skillNodes[line.From].Reveal > 0)
                {
                    shown = to.Done ? 3 : (w.Upgrades.Level(line.Id) >= line.Level ? 2 : 1);
                }
                if (shown == line.Shown)
                { continue; }
                line.Shown = shown;
                line.Line.gameObject.SetActive(shown != 0);
                line.Line.State(shown >= 2, shown == 1);
            }
        }

        /// <summary>
        /// Share of the next level's price already in the wallet, round the rim (written only when it moves). Only a
        /// level that is for sale fills it, so a closed ring always means "can be bought now".
        /// </summary>
        private void ShowSkillFill(SkillNode node)
        {
            float share = 0f;
            if (node.Reveal == 2 && SkillTierCurrent(node) && w.Upgrades.ForSale(node.Def))
            {
                long cost = w.Upgrades.NextCost(node.Def);
                share = cost > 0 ? Mathf.Clamp01((float)((double)w.Wallet.BalanceCents / cost)) : 1f;
            }
            if (Mathf.Abs(share - node.FillShown) < 0.002f && (share < 1f || node.FillShown >= 1f))
            { return; }
            node.FillShown = share;
            float left = share * 4f * SkillTile;
            for (int b = 0; b < 5; b++)
            {
                float full = b == 0 || b == 4 ? SkillTile * 0.5f : SkillTile;
                float len = Mathf.Clamp(left, 0f, full);
                left -= full;
                // Bars 0, 2, 4 run along the top or bottom; 1 and 3 down or up a side.
                node.Bars[b].sizeDelta = b == 1 || b == 3 ? new Vector2(SkillRim, len) : new Vector2(len, SkillRim);
            }
        }

        /// <summary>Where each rim bar starts (its pivot), going clockwise from the top centre.</summary>
        private static readonly Vector2[] BarAnchor =
        {
            new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 1f)
        };

        private bool SkillLastTile(SkillNode node)
        {
            int last = node.Def.costs != null ? node.Def.costs.Length : 0;
            if (node.Def.maxBuyLevel >= 0)
            {
                last = Mathf.Min(last, node.Def.maxBuyLevel);
            }
            return node.Last >= last;
        }

        /// <summary>A tile that is not shown although it hangs from an owned one: nothing hangs from it on screen either.</summary>
        private bool SkillHeldBack(SkillNode node)
        {
            if (node.Owned)
            { return false; }
            string waitId;
            int waitLevel;
            return w.Upgrades.EffectLocked(node.Def) || SkillTileWaits(node, out waitId, out waitLevel);
        }

        private bool SkillOpened(SkillNode node)
        {
            if (node.Owned || node.Links.Length == 0)
            { return true; }
            for (int k = 0; k < node.Links.Length; k++)
            {
                if (skillNodes[node.Links[k]].Owned)
                { return true; }
            }
            return false;
        }

        private void ShowSkillNode(SkillNode node, int reveal)
        {
            UpgradeDef d = node.Def;
            int level = w.Upgrades.Level(d.id);
            bool maxed = level >= node.Last;
            bool can = reveal == 2 && SkillTierCurrent(node) && w.Upgrades.CanBuy(d);
            string needId = null;
            int needLevel = 0;
            bool waits = reveal != 0 && SkillTileWaits(node, out needId, out needLevel);
            long key = ((long)reveal << 40) ^ ((long)level << 8) ^ (maxed ? 2L : 0L) ^ (can ? 1L : 0L) ^ ((long)needLevel << 24);
            if (key == node.Key && (object)needId == (object)node.NeedId)
            { return; }
            node.NeedId = needId;
            // Shown more than before (not the first fill when the web opens): it appears. New lines only when it was hidden.
            bool came = node.Reveal >= 0 && reveal > node.Reveal;
            // A shown tile whose wait just ended (its key skill reached the level): the same pop as a new tile, so the
            // moment it opens is seen, not found later.
            bool freed = node.Reveal == 2 && reveal == 2 && node.Waited && !waits;
            bool newLines = node.Reveal == 0;
            if (reveal != 0)
            {
                node.Waited = waits;
            }
            node.Key = key;
            node.Reveal = reveal;
            node.Button.Rt.gameObject.SetActive(reveal != 0);
            if (node.Pocket != null)
            {
                node.Pocket.gameObject.SetActive(reveal != 0);
            }
            for (int k = 0; k < node.Rails.Length; k++)
            {
                SkillNode parent = skillNodes[node.Links[k]];
                node.Rails[k].gameObject.SetActive(reveal != 0);
                node.Rails[k].State(node.Owned && parent.Owned, reveal == 1);
            }
            if (reveal == 0)
            { return; }
            node.Mount.sprite = MineArt.Socket(can);
            SizeSkillText(node);
            if ((came || freed) && !DeviceSettings.ReduceMotion)
            {
                StartSkillAppear(node, came && newLines);
            }
            bool crew = SkillIsCrew(d) && reveal == 2;
            node.Badge.gameObject.SetActive(crew);
            node.BadgeBack.gameObject.SetActive(crew);
            node.Check.gameObject.SetActive(can || maxed);
            if (can || maxed) node.Check.sprite = MineArt.SkillPin(can,maxed);
            node.HoverShown = node.Button.Fx != null && node.Button.Fx.Hover;
            ShowSkillFace(node);
            // What opens it, in the corner: the glyph of the skill it waits for and that skill's level.
            node.NeedIcon.gameObject.SetActive(waits);
            node.NeedLevel.gameObject.SetActive(waits);
            bool needCrew = waits && needId.StartsWith("crew.", StringComparison.Ordinal);
            node.NeedCrew.gameObject.SetActive(needCrew);
            if (waits)
            {
                Sprite g = UiKit.Ic(SkillGlyph(needId));
                node.NeedIcon.sprite = g != null ? g : UiKit.Ic("upgrade");
                node.NeedLevel.text = needLevel.ToString(CultureInfo.InvariantCulture);
            }
            if (reveal == 1)
            {
                node.Icon.sprite = UiKit.Ic("lock");
                node.Icon.color = UiKit.MutedIcon;
                node.Level.text = "";
                return;
            }
            node.Icon.sprite = node.Glyph;
            node.Icon.color = node.Badge.color = waits ? UiKit.MutedIcon : Color.white;
            // Only count the levels on this tile, including the shorter final tile.
            int size = node.Last - node.First + 1;
            int mine = level - node.First + 1;
            // Past the sale cap (an old save) the last tile counts on, so the chip matches the card's value.
            mine = SkillLastTile(node) ? Mathf.Max(0, mine) : Mathf.Clamp(mine, 0, size);
            node.Level.text = d.unit == "unlock" || mine == 0 ? "" : mine.ToString(CultureInfo.InvariantCulture) + "/" + Mathf.Max(size, mine).ToString(CultureInfo.InvariantCulture);
        }

        // A hover previews the card. Only a click pins the selection.
        private void ShowSkillFace(SkillNode node)
        {
            bool pinned = skillCardPinned && skillCardNode == node;
            bool open = node.Reveal == 2 && !node.Waited;
            int face = pinned ? MineArt.SelectedFace : node.HoverShown ? MineArt.OptionHover : MineArt.OptionFace;
            node.Face.color = open ? MineArt.Paint(face) : SkillDark;
            node.Level.color = open ? UiKit.ActionInk : UiKit.MutedInk;
            node.Legend.color = pinned ? Theme.Amber : open ? Theme.Bone : UiKit.MutedInk;
        }

        /// <summary>Every frame while the web is open: a tile under the pointer changes its face (a bool compare per tile).</summary>
        private void TickSkillHover()
        {
            if (skillNodes == null)
            { return; }
            SkillNode over = null;
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode node = skillNodes[i];
                if (node.Reveal <= 0 || node.Button.Fx == null)
                { continue; }
                bool hover = node.Button.Fx.Hover;
                if (hover && node.Reveal == 2)
                {
                    over = node;
                }
                if (hover == node.HoverShown)
                { continue; }
                node.HoverShown = hover;
                ShowSkillFace(node);
            }
            // Pointing at an open tile shows its card; it stays while the pointer is on the tile or the card.
            bool dragging = Mouse.current != null && Mouse.current.leftButton.isPressed;
            if (over != null && over != skillCardNode && !dragging)
            {
                ShowSkillCardFor(over);
                skillCardAway = 0f;
                return;
            }
            if (skillCardNode == null || skillCardPinned)
            { return; }
            bool onCard = Mouse.current != null && RectTransformUtility.RectangleContainsScreenPoint(skillCard, Mouse.current.position.ReadValue(), null);
            if (over == skillCardNode || onCard)
            {
                skillCardAway = 0f;
                return;
            }
            skillCardAway += UiTime.Delta;
            if (skillCardAway >= SkillCardGrace)
            {
                CloseSkillCard();
            }
        }

        // ------------------------------------------------------------------ a skill appearing

        /// <summary>The line runs out from the parent to the new tile.</summary>
        private const float AppearLine = 0.2f;
        /// <summary>Whole pop of the tile after the line: grow 0.15, wobble 0.2, settle 0.15.</summary>
        private const float AppearPop = 0.5f;
        /// <summary>From the small square to past full size.</summary>
        private const float AppearGrow = 0.15f;
        /// <summary>Left-right twice, each swing smaller, at the larger size.</summary>
        private const float AppearWobble = 0.2f;
        private const float AppearFrom = 0.3f;
        private const float AppearOver = 1.1f;
        private const float AppearAngle = 10f;

        /// <summary>
        /// What a purchase set free comes in: a node that was hidden first gets its lines run out from the parent
        /// (0.2 s), then the tile pops (0.5 s): 0.3 to 1.1 in 0.15 s, a left-right wobble twice in 0.2 s that dies down,
        /// back to 1 and level in what is left. A lock turning into a skill has its line already and pops at once.
        /// </summary>
        private void StartSkillAppear(SkillNode node, bool newLines)
        {
            node.AppearT = 0f;
            node.PopAt = newLines && node.Rails.Length > 0 ? AppearLine : 0f;
            for (int k = 0; k < node.Rails.Length && newLines; k++)
            {
                node.Rails[k].Grow(0f);
            }
            if (node.Pocket != null && node.PopAt > 0f)
            {
                // The track reaches the spot first; the hole opens with the tile.
                node.Pocket.gameObject.SetActive(false);
            }
            RectTransform rt = node.Button.Rt;
            UiMotion.Stop(rt);
            float s = node.PopAt > 0f ? 0f : AppearFrom;
            rt.localScale = new Vector3(s, s, 1f);
            rt.localRotation = Quaternion.identity;
        }

        /// <summary>Every frame while the web is open; only nodes that are appearing are written.</summary>
        private void TickSkillAppear(float dt)
        {
            if (skillNodes == null)
            { return; }
            for (int i = 0; i < skillNodes.Length; i++)
            {
                SkillNode node = skillNodes[i];
                if (node.AppearT < 0f)
                { continue; }
                float t = node.AppearT + dt;
                node.AppearT = t;
                if (node.PopAt > 0f)
                {
                    float u = UiMotion.Evaluate(Ease.OutCubic, Mathf.Clamp01(t / AppearLine));
                    for (int k = 0; k < node.Rails.Length; k++)
                    {
                        node.Rails[k].Grow(u);
                    }
                }
                RectTransform rt = node.Button.Rt;
                float p = t - node.PopAt;
                if (p < 0f)
                { continue; }
                if (node.Pocket != null && !node.Pocket.gameObject.activeSelf)
                {
                    node.Pocket.gameObject.SetActive(true);
                }
                float scale;
                float angle = 0f;
                if (p < AppearGrow)
                {
                    scale = Mathf.LerpUnclamped(AppearFrom, AppearOver, UiMotion.Evaluate(Ease.OutCubic, p / AppearGrow));
                }
                else if (p < AppearGrow + AppearWobble)
                {
                    scale = AppearOver;
                    float u = (p - AppearGrow) / AppearWobble;
                    // Two full swings (left, right, left, right), the size of each falling to nothing by the end.
                    angle = AppearAngle * (1f - u) * Mathf.Sin(u * 4f * Mathf.PI);
                }
                else if (p < AppearPop)
                {
                    float u = (p - AppearGrow - AppearWobble) / (AppearPop - AppearGrow - AppearWobble);
                    scale = Mathf.LerpUnclamped(AppearOver, 1f, UiMotion.Evaluate(Ease.OutCubic, u));
                }
                else
                {
                    scale = 1f;
                    node.AppearT = -1f;
                }
                rt.localScale = new Vector3(scale, scale, 1f);
                rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        /// <summary>For probes and shots: the tile of a skill while the web is open and the tile is there.</summary>
        public RectTransform SkillNodeRect(string id)
        {
            if (skillNodes == null)
            { return null; }
            int i = SkillIndexOf(id);
            return i >= 0 && skillNodes[i].Reveal != 0 ? skillNodes[i].Button.Rt : null;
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

        /// <summary>For probes: what the skill's first tile shows in its need badge (false: no badge or not shown).</summary>
        public bool SkillNeedProbe(string id, out string needId, out int needLevel)
        {
            needId = null;
            needLevel = 0;
            if (skillNodes == null)
            { return false; }
            int i = SkillIndexOf(id);
            if (i < 0 || skillNodes[i].Reveal == 0 || !skillNodes[i].NeedIcon.gameObject.activeSelf)
            { return false; }
            return SkillTileWaits(skillNodes[i], out needId, out needLevel);
        }

        /// <summary>For probes: the tile's scale and angle (-180..180) and how far its first line has run (0..1).</summary>
        public bool SkillAppearProbe(string id, out float scale, out float angle, out float line)
        {
            scale = 0f;
            angle = 0f;
            line = 0f;
            if (skillNodes == null)
            { return false; }
            int i = SkillIndexOf(id);
            if (i < 0)
            { return false; }
            SkillNode node = skillNodes[i];
            RectTransform rt = node.Button.Rt;
            scale = rt.localScale.x;
            angle = Mathf.DeltaAngle(0f, rt.localEulerAngles.z);
            if (node.Rails.Length > 0) line = node.Rails[0].Progress;
            return rt.gameObject.activeInHierarchy;
        }

        /// <summary>For shots: one wheel notch at the middle of the web (below zero: out).</summary>
        public void SkillWheel(float notches)
        {
            if (skillRoot != null)
            {
                ZoomSkillWeb(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), notches);
            }
        }

        public RectTransform SkillBuyRect
        {
            get { return skillCard != null && skillCard.gameObject.activeSelf ? skillCardBuy.Rt : null; }
        }

        public RectTransform SkillCloseRect
        {
            get { return skillRoot != null ? skillClose.Rt : null; }
        }

        public RectTransform SkillFitRect { get; private set; }

        public RectTransform StageEndRect
        {
            get { return stripRoot != null && stripRoot.gameObject.activeSelf ? stripEnd.Rt : null; }
        }

        /// <summary>For probes and shots: opens the card of a skill as a click on its tile would.</summary>
        public void SkillPress(string id)
        {
            if (skillNodes == null)
            { return; }
            int i = SkillIndexOf(id);
            if (i >= 0)
            {
                OnSkillNode(skillNodes[i]);
            }
        }

        public void SkillBuyPress()
        {
            if (skillCardNode != null)
            {
                BuySkill();
            }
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
