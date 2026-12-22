using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Depth, earnings and the office shortcut. Continuous mines keep
    /// automatic mining beside the player instead of resizing this strip.
    /// </summary>
    public sealed partial class FrontEnd
    {
        private const float StripHeight = 68f;
        private const float StripBar = 196f;
        private const float StripWidth = 680f;
        internal Vector2 StagePausePosition
        {
            get
            {
                var row = returnRow != null && returnRow.gameObject.activeSelf ? returnRow : rushTag;
                float extra = row != null && row.gameObject.activeSelf ? row.rect.height - row.anchoredPosition.y : 0f;
                if (stripRoot == null || !stripRoot.gameObject.activeSelf) return new Vector2(0,-Theme.Edge);
                return stripRoot.anchoredPosition - new Vector2(0, StripHeight + extra + Theme.S8);
            }
        }
        private const float TimerWidth = 92f;
        private const float TimerSlot = TimerWidth + 16f;

        private RectTransform stripRoot;
        private CanvasGroup stripGroup;
        private UiKit.Bar stripBar;
        private Image stripBarFill;
        private Text stripStage;
        private Text stripDepth;
        /// <summary>What this dig has earned so far (every sale, mine and the crew's).</summary>
        private Text stripEarned;
        private System.Numerics.BigInteger stripEarnedShown = -1;
        private int stripStockRevision = -1;
        private RectTransform stripTimer;
        private Text stripRemaining, stripActivity;
        private int stripActivityShown;
        private UiKit.Bar stripCharge;
        private CanvasGroup stripTimerGroup;
        private int stripSecondsShown = -1;
        private UiKit.UiButton stripEnd;
        private int stripDepthShown = int.MinValue;
        private int stripStageShown = int.MinValue;
        private bool stripClearedShown;
        private bool stripOilReady;
        private bool stripOn;
        private float stripPoll;

        private void BuildStageStrip()
        {
            stripRoot = UiKit.Rect("StageStrip", layer);
            UiKit.Place(stripRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -Theme.Edge), new Vector2(StripWidth, StripHeight));
            UiKit.OwnCanvas(stripRoot, true);
            stripGroup = stripRoot.gameObject.AddComponent<CanvasGroup>();
            Image bg = MineArt.ShiftPlate(stripRoot, brass:true);
            bg.raycastTarget = true;
            Image pick = MineArt.ShiftEmblem(stripRoot, UiKit.Ic("pickaxe"));
            stripStage = UiKit.Bold(stripRoot, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            stripDepth = UiKit.Line(stripRoot, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            stripBar = UiKit.MakeBar(stripRoot, Theme.Amber);
            MineArt.ShiftGauge(stripBar);
            fieldGoal = PlaceStageProgress(pick,stripStage,stripDepth,stripBar);
            stripBarFill = stripBar.FillImage;
            stripEarned = UiKit.Line(stripRoot, "", Theme.F18, Theme.Positive, TextAnchor.MiddleCenter);
            stripEarned.resizeTextForBestFit = true;
            stripEarned.resizeTextMinSize = 13;
            stripEarned.resizeTextMaxSize = Theme.F18;
            UiKit.TopLeft(stripEarned.rectTransform, 400, 0, 136, StripHeight);
            stripTimer = UiKit.Rect("AutoMiningTimer", stripRoot);
            UiKit.TopLeft(stripTimer, StripWidth - 140, 0, TimerWidth, StripHeight);
            stripTimerGroup = stripTimer.gameObject.AddComponent<CanvasGroup>();
            stripTimerGroup.blocksRaycasts = false;
            Image icon = UiKit.Icon(stripTimer, UiKit.Ic("dynamite"), 24f, Theme.Bone);
            UiKit.TopLeft(icon.rectTransform, 0, 7, 24, 24);
            stripRemaining = UiKit.Line(stripTimer, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            stripRemaining.name = "Remaining";
            UiKit.TopLeft(stripRemaining.rectTransform, 26, 6, TimerWidth - 26, 24);
            stripActivity = UiKit.Line(stripTimer, "", Theme.F15, Theme.Mid, TextAnchor.MiddleCenter);
            stripActivity.name = "ActiveWindow";
            UiKit.TopLeft(stripActivity.rectTransform, 0, 39, TimerWidth, 22);
            stripSecondsShown = stripActivityShown = int.MinValue;
            stripCharge = UiKit.MakeBar(stripTimer, Theme.Amber);
            MineArt.ShiftGauge(stripCharge);
            UiKit.TopLeft(UiKit.BarRect(stripCharge), 0, 31, TimerWidth, 8);
            stripTimer.gameObject.SetActive(false);
            stripEnd = UiKit.Button(stripRoot, UiKit.Ic("exit"), loc.T(w.ContinuousMining ? "stage.office" : "stage.end"),
                Theme.F18, ButtonKind.Secondary, () =>
                {
                    if (w.ReturningToPost) w.CancelReturn();
                    else if (w.ContinuousMining) ReturnToOffice();
                    else w.RequestStageEnd();
                    stripPoll = 0;
                }, fallbackClick: false);
            stripEnd.Rt.name = "PostReturn";
            MineArt.ShiftButton(stripEnd);
            if (w.ContinuousMining) stripEnd.Tip(loc.T("stage.office"), null, loc.T("haul.office"));
            PlaceStripEnd(StripWidth);
            stripRoot.gameObject.SetActive(false);
        }

        private void PlaceStripEnd(float width)
        {
            const float height = HudController.ActionHeight;
            UiKit.TopLeft(stripEnd.Rt, width - 140, (StripHeight - height) * .5f, 128, height);
        }

        private void UpdateStageTimer()
        {
            bool unlocked = !w.ContinuousMining && w.AutoDynamiteUnlocked && !w.ReturningToPost && !w.DispatchRun;
            if (unlocked != stripTimer.gameObject.activeSelf)
            {
                stripTimer.gameObject.SetActive(unlocked);
                float width = unlocked ? StripWidth + TimerSlot : StripWidth;
                stripRoot.sizeDelta = new Vector2(width, StripHeight);
                PlaceStripEnd(width);
            }
            if (!unlocked) return;

            // Follow simulation time at every speed. Only redraw when a second or a pixel changes.
            float remaining = w.DynamiteRemainingSeconds;
            int active = Mathf.CeilToInt(w.AutoMiningTimeLeft);
            if (stripActivityShown != active)
            {
                stripActivityShown = active;
                stripActivity.text = active>0 ? loc.F("stage.auto.active", active) : loc.T("stage.auto.restart");
                stripActivity.color = active<=w.DynamiteIntervalSeconds ? Theme.Amber : Theme.Mid;
            }
            // Do not promise another throw when the interval would end after the cutoff.
            bool nextThrow = active > 0 && remaining <= w.AutoMiningTimeLeft + .0001f;
            int seconds = active == 0 ? -2 : nextThrow ? Mathf.CeilToInt(remaining) : -1;
            if (seconds != stripSecondsShown)
            {
                stripSecondsShown = seconds;
                stripRemaining.text = active == 0 ? loc.T("stage.auto.idle") : nextThrow ? UiFmt.Span(seconds, loc) : "-";
            }
            float progress = nextThrow ? 1f - remaining / Mathf.Max(.01f, w.DynamiteIntervalSeconds) : 0f;
            stripCharge.Set(Mathf.Round(progress * TimerWidth) / TimerWidth);
            float opacity = !host.IsPaused && (active==0 || w.Player.CanStartMining) ? 1f : .58f;
            if (stripTimerGroup.alpha != opacity) stripTimerGroup.alpha = opacity;
        }

        private void TickStageStrip(float dt)
        {
            bool on = w.StagePhase == StagePhase.Running && !host.MenuOpen && !SystemOpen && !ConfirmOpen && !WorkshopOpen && hud.Panels.Open == PanelId.None && hubRoot == null && hud.ChromeVisible;
            TickDispatch(on, dt);
            if (on != stripOn || stripRoot == null)
            {
                if (stripRoot == null)
                {
                    BuildStageStrip();
                }
                stripOn = on;
                stripRoot.gameObject.SetActive(on);
                stripPoll = 0f;
            }
            if (!on)
            { return; }
            TickRushFx(dt);
            UpdateStageTimer();
            // At the smallest logical width, a large balance and depth can reach the centre.
            // Extend the timer to the right without moving the stage and depth labels.
            float extension = (stripRoot.sizeDelta.x - StripWidth) * .5f;
            float clear = Mathf.Max(extension, Mathf.Ceil(hud.ChipsRight + 12 - (hud.LogicalSize.x - stripRoot.sizeDelta.x) * .5f));
            if (stripRoot.anchoredPosition.x != clear) stripRoot.anchoredPosition = new Vector2(clear, -Theme.Edge);
            stripPoll -= dt;
            if (stripPoll > 0f)
            { return; }
            stripPoll = 0.1f;
            if (w.StageNumber != stripStageShown)
            {
                stripStageShown = w.StageNumber;
                stripDepthShown = int.MinValue;
            }
            // Tenths of a metre: the text is rewritten ten times per metre dug, not every frame.
            int tenths = (int)Math.Floor(Math.Max(0.0, w.StageDeepMeters) * 10.0);
            bool closing = w.ReturningToPost;
            TickReturnStatus(closing);
            bool install = w.ContinuousMining && w.OilFieldReached && !w.OilPipeInstalled;
            if (install != stripOilReady)
            {
                stripOilReady = install;
                stripDepthShown = int.MinValue;
                stripEarnedShown = -1;
                stripStockRevision = -1;
                stripEarned.color = install ? Theme.Amber : Theme.Positive;
                if (install) stripEarned.text = loc.T("stage.pipe_next");
            }
            if (tenths != stripDepthShown || w.StageCleared != stripClearedShown || closing != returnShown)
            {
                returnShown = closing;
                stripDepthShown = tenths;
                stripClearedShown = w.StageCleared;
                bool returnForGoal = w.ContinuousMining ? install : w.StageCleared;
                stripEnd.SetKind(!closing && returnForGoal ? ButtonKind.Light : ButtonKind.Secondary);
                stripEnd.SetText(closing ? ColonyText("취소", "Cancel", "取消") :
                    w.ContinuousMining ? loc.T("stage.office") :
                    w.StageCleared ? ColonyText("귀환", "Return", "帰還") : loc.T("stage.end"));
                stripStage.text = w.FinalStage && w.StageCleared && !w.OilPipeInstalled
                    ? loc.T("stage.oil_found") : loc.F("stage.title", w.StageNumber);
                if (w.FinalStage) RefreshOilGoal(fieldGoal);
                stripBar.Set(w.StageProgress);
                stripBarFill.color = w.StageCleared ? Theme.Positive : Theme.Amber;
                SetStageDepth(stripDepth,tenths / 10.0);
            }
            if (!install && w.ContinuousMining)
            {
                if (stripStockRevision == w.Market.Revision) return;
                stripStockRevision = w.Market.Revision;
                stripEarned.text = ColonyText("창고 ", "Stock ", "倉庫 ") + UiFmt.Mass(w.Market.Grams());
            }
            else if (!install && w.StageEarnedCents != stripEarnedShown)
            {
                stripEarnedShown = w.StageEarnedCents;
                stripEarned.text = "+" + UiFmt.Money(w.StageEarnedCents);
            }
        }
    }
}
