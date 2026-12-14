using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Stage rules, during a dig: one strip at the top centre. How deep the pit is against the stage's depth (a bar and
    /// two numbers), the sticks of dynamite left as the button that takes one in hand (Q; the next left click throws it),
    /// and the button that closes the dig.
    /// </summary>
    public sealed partial class FrontEnd
    {
        private const float StripHeight = 64f;
        private const float StripBar = 186f;

        private RectTransform stripRoot;
        private CanvasGroup stripGroup;
        private UiKit.Bar stripBar;
        private Image stripBarFill;
        private Text stripStage;
        private Text stripDepth;
        /// <summary>What this dig has earned so far (every sale, mine and the crew's).</summary>
        private Text stripEarned;
        private System.Numerics.BigInteger stripEarnedShown = -1;
        private UiKit.UiButton stripDynamite;
        private Text stripDynamiteKey;
        private bool stripAimShown;
        private UiKit.UiButton stripEnd;
        private int stripDepthShown = int.MinValue;
        private int stripSticksShown = int.MinValue;
        private int stripStageShown = int.MinValue;
        private bool stripClearedShown;
        private bool stripOn;
        private float stripPoll;

        private void BuildStageStrip()
        {
            stripRoot = UiKit.Rect("StageStrip", layer);
            const float width = 754f;
            UiKit.Place(stripRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -Theme.Edge), new Vector2(width, StripHeight));
            UiKit.OwnCanvas(stripRoot, true);
            stripGroup = stripRoot.gameObject.AddComponent<CanvasGroup>();
            Image bg = MineArt.Frame(stripRoot, Theme.Ink800, true);
            bg.raycastTarget = true;
            Image pick = UiKit.Icon(stripRoot, UiKit.Ic("pickaxe"), 32f, Theme.Bone);
            UiKit.TopLeft(pick.rectTransform, 16, 16, 32, 32);
            stripStage = UiKit.Line(stripRoot, "", Theme.F18, Theme.Amber, TextAnchor.MiddleLeft);
            UiKit.TopLeft(stripStage.rectTransform, 54, 0, 150, StripHeight);
            stripDepth = UiKit.Line(stripRoot, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.TopLeft(stripDepth.rectTransform, 184, 7, StripBar, 28);
            stripBar = UiKit.MakeBar(stripRoot, Theme.Info);
            UiKit.TopLeft(UiKit.BarRect(stripBar), 184, 37, StripBar, 12);
            stripBarFill = stripBar.FillImage;
            stripEarned = UiKit.Line(stripRoot, "", Theme.F18, Theme.Positive, TextAnchor.MiddleCenter);
            UiKit.TopLeft(stripEarned.rectTransform, 376, 0, 146, StripHeight);
            stripDynamite = UiKit.Button(stripRoot, UiKit.Ic("dynamite"), "", Theme.F18, ButtonKind.Ghost, () => host.ToggleDynamiteAim());
            UiKit.TopLeft(stripDynamite.Rt, 522, 10, 66, 44);
            stripDynamiteKey = UiKit.Line(stripRoot, GameKeys.LabelOf(GameAction.Dynamite), Theme.F18, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopLeft(stripDynamiteKey.rectTransform, 588, 0, 16, StripHeight);
            // StageEnded supplies the return sound on the next simulation tick.
            stripEnd = UiKit.Button(stripRoot, UiKit.Ic("exit"), loc.T("stage.end"), Theme.F18, ButtonKind.Secondary,
                () => w.RequestStageEnd(), fallbackClick: false);
            UiKit.TopLeft(stripEnd.Rt, width - 138, 10, 128, 44);
            stripRoot.gameObject.SetActive(false);
        }

        private void TickStageStrip(float dt)
        {
            bool on = w.StagePhase == StagePhase.Running && !host.MenuOpen && !SystemOpen && !ConfirmOpen && hud.Panels.Open == PanelId.None && hubRoot == null && hud.ChromeVisible;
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
            // At the smallest logical width, a large balance and depth can reach the centre.
            float clear = Mathf.Max(0, Mathf.Ceil(hud.ChipsRight + 12 - (hud.LogicalSize.x - stripRoot.sizeDelta.x) * .5f));
            if (stripRoot.anchoredPosition.x != clear) stripRoot.anchoredPosition = new Vector2(clear, -Theme.Edge);
            bool aim = host.DynamiteAiming;
            if (aim != stripAimShown)
            {
                stripAimShown = aim;
                stripDynamite.SetSelected(aim);
            }
            stripPoll -= dt;
            if (stripPoll > 0f)
            { return; }
            stripPoll = 0.1f;
            if (w.StageNumber != stripStageShown)
            {
                stripStageShown = w.StageNumber;
                stripStage.text = loc.F("stage.title", w.StageNumber);
                stripDepthShown = int.MinValue;
            }
            // Tenths of a metre: the text is rewritten ten times per metre dug, not every frame.
            int tenths = (int)Math.Floor(Math.Max(0.0, w.StageDeepMeters) * 10.0);
            if (tenths != stripDepthShown || w.StageCleared != stripClearedShown)
            {
                stripDepthShown = tenths;
                stripClearedShown = w.StageCleared;
                stripBar.Set(w.StageProgress);
                stripBarFill.color = w.StageCleared ? Theme.Positive : Theme.Info;
                stripDepth.color = w.StageCleared ? Theme.Positive : Theme.Bone;
                stripDepth.text = UiFmt.Length(tenths / 10.0) + " / " + UiFmt.Length(w.StageGoalDepth);
                if (stripDepth.preferredWidth > StripBar)
                {
                    stripDepth.text = (tenths / 10.0).ToString("0.#", CultureInfo.InvariantCulture) + " / " +
                        w.StageGoalDepth.ToString("0.#", CultureInfo.InvariantCulture) + UiFmt.Nb + "m";
                }
            }
            if (w.StageEarnedCents != stripEarnedShown)
            {
                stripEarnedShown = w.StageEarnedCents;
                stripEarned.text = "+" + UiFmt.Money(w.StageEarnedCents);
            }
            int sticks = w.PlayerDynamite;
            if (sticks != stripSticksShown)
            {
                stripSticksShown = sticks;
                bool any = sticks > 0;
                stripRoot.sizeDelta = new Vector2(any ? 754f : 660f, StripHeight);
                UiKit.TopLeft(stripEnd.Rt, stripRoot.sizeDelta.x - 138, 10, 128, 44);
                stripDynamite.Rt.gameObject.SetActive(any);
                stripDynamiteKey.gameObject.SetActive(any);
                stripDynamite.Label.text = sticks.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
