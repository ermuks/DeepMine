using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Which tool is in hand, and everything that says so: the build tool's dock at the bottom centre (there only while a
    /// build or demolish tool is in hand), one quiet hint line above it, the frame along the screen edge, and the time
    /// dock at the bottom right with the "paused" chip at the top.
    /// </summary>
    public sealed partial class HudController
    {
        private const float ToolInset = 8f;
        private const float ToolDockHeight = ActionHeight + 2f * ToolInset;
        private const float ContextY = ToolInset;
        // The dock fades in over 110 ms and out in 90 ms; it takes clicks from the first frame all the same.
        private const float ContextOut = 0.09f;
        private const float ContextFade = 0.11f;
        private const float HintHeight = 32f;
        // The hint line cross-fades to a new sentence (H6): the old words out in 90 ms, the new ones in from 40 ms over
        // 120 ms, the line taking its new width in 120 ms (growing fast at first, shrinking slowly at first).
        private const float HintOut = 0.09f;
        private const float HintIn = 0.12f;
        private const float HintInDelay = 0.04f;
        /// <summary>Keep transport controls on the same baseline as the miner's vitals.</summary>
        private const float TimeDockHeight = CapsuleHeight;
        // 38.4 screen pixels at 1280 x 720, with the same target height across HUD docks.
        internal const float ActionHeight = 48f;
        private const float TimeButton = ActionHeight;
        private const float TimeInset = (TimeDockHeight - TimeButton) * 0.5f;
        private const float SpeedButtonWidth = 100f;
        /// <summary>
        /// The frame's group rests at this alpha so that a tool change can flash it up to 1: 2.7 times the light, which
        /// the eye reads as the design's "x1.6" (blending is linear), and which stays under 0.85 for every tool.
        /// </summary>
        private const float FrameRest = 0.37f;
        private const float FramePulse = 0.22f;
        private const float FrameFade = 0.15f;

        private RectTransform toolArea;
        private RectTransform toolDock;
        private CanvasGroup toolGroup;
        private UiKit.Frame toolFrame;
        private RectTransform timeDock;
        /// <summary>Width of the build tool's dock as last laid out (0 before the first build tool).</summary>
        private float toolDockWidth;
        private float buildChipWidth;
        private RectTransform buildChip;
        private Image buildIcon;
        private Text buildName;
        private UiKit.UiButton modeCancelButton;
        /// <summary>The close button's tooltip: while it is up the hint line fades out (critique round 3, E14).</summary>
        private UiTip cancelTip;
        private RectTransform hintChip;
        private UiKit.Frame hintFrame;
        private CanvasGroup hintGroup;
        /// <summary>The words shown now: one of the two faces that cross-fade (H6).</summary>
        private Text hintText;
        private readonly Text[] hintTexts = new Text[2];
        private int hintFace;
        /// <summary>The tool whose sentence the hint line shows: only a new tool cross-fades it (H6).</summary>
        private InteractionMode hintMode = (InteractionMode)(-1);
        private float hintMaxWidth = 720f;
        private string shownHint;
        private string hintRaw;
        private string hintClean;
        private bool hintVisible;

        private UiKit.UiButton pauseButton;
        private UiKit.UiButton speedButton;
        private UiTip pauseTip;
        private UiTip speedTip;
        private RectTransform pauseChip;
        private CanvasGroup pauseGroup;
        private RectTransform frameLayer;
        private CanvasGroup frameGroup;
        private Image modeFrame;
        /// <summary>A 1 px dark line just inside the normal view's band (E13: over the day sky the band alone was 4 RGB from it).</summary>
        private readonly Image[] frameLines = new Image[4];
        private static readonly Color FrameLine = Theme.Alpha(Theme.Ink900Solid, 0.55f);

        private bool modeShown;
        private InteractionMode shownMode;
        private bool framePaused;
        private int shownPaused = -1;
        private float shownSpeed = -1f;
        private int speedLit = -1;
        private float tipSpeed = -1f;
        private Vector2 pauseChipAt = new Vector2(1f, 1f);

        private void BuildTools()
        {
            // A point at the bottom centre: the dock and the hint line sit on it.
            toolArea = UiKit.Rect("ToolArea", chrome);
            UiKit.Place(toolArea, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Theme.Edge), Vector2.zero);
            // Own canvas: the dock comes and goes here, and the hint line changes with the pointer.
            UiKit.OwnCanvas(toolArea, true);
            // A clear raycast target as wide as the dock is, under its face (UiKit.Frame).
            Image dock = UiKit.Flat("ToolDock", toolArea, Theme.Clear);
            toolDock = dock.rectTransform;
            UiKit.Place(toolDock, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero, new Vector2(0f, ToolDockHeight));
            toolFrame = UiKit.MakeFrame(toolDock, 12, Theme.Ink800, Theme.HudEdge, false, Theme.TopHighlight);
            toolFrame.SetSize(new Vector2(0f, ToolDockHeight), 0f);
            toolGroup = toolDock.gameObject.AddComponent<CanvasGroup>();
            toolGroup.alpha = 0f;
            toolGroup.blocksRaycasts = false;
            toolGroup.interactable = false;
            BuildBuildChip();
            // One quiet line above the dock: what a click does now. A Frame, so that a new sentence takes its width over
            // 120 ms while the two cross-fade (H6).
            hintChip = UiKit.Rect("Hint", toolArea);
            UiKit.Place(hintChip, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, ToolDockHeight + Theme.S8), new Vector2(200f, HintHeight));
            hintFrame = UiKit.MakeFrame(hintChip, 8, Theme.Ink800, Theme.HudEdge, false, Theme.TopHighlight);
            hintFrame.SetSize(new Vector2(200f, HintHeight), 0f);
            hintGroup = hintChip.gameObject.AddComponent<CanvasGroup>();
            hintGroup.blocksRaycasts = false;
            hintGroup.interactable = false;
            hintGroup.alpha = 0f;
            for (int i = 0; i < hintTexts.Length; i++)
            {
                // White underneath: Mid comes through the renderer.
                Text t = UiKit.Lift(UiKit.Line(hintChip, "", Theme.F15, Color.white, TextAnchor.MiddleCenter));
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Stretch(t.rectTransform, Theme.S12, 0, Theme.S12, 0);
                t.canvasRenderer.SetColor(i == 0 ? Theme.Mid : Theme.Alpha(Theme.Mid, 0f));
                hintTexts[i] = t;
            }
            hintText = hintTexts[0];
        }

        /// <summary>The build and demolish tools' glyph, name and close button.</summary>
        private void BuildBuildChip()
        {
            buildChip = UiKit.Rect("BuildChip", toolDock);
            UiKit.TopLeft(buildChip, ToolInset, ContextY, 200f, ActionHeight);
            buildIcon = UiKit.Icon(buildChip, UiKit.Ic("lift"), Theme.IconInline, Color.white);
            UiKit.TopLeft(buildIcon.rectTransform, ChipPad, (ActionHeight - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
            buildName = UiKit.Lift(UiKit.Bold(buildChip, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
            buildName.horizontalOverflow = HorizontalWrapMode.Overflow;
            modeCancelButton = UiKit.IconButton(buildChip, UiKit.Ic("close"), ActionHeight, Theme.IconInline, ButtonKind.Secondary, () => host.SetMode(InteractionMode.Normal));
            cancelTip = modeCancelButton.Tip(loc.T("tip.cancel"), "Esc").At(TipSide.Above).Against(TipAnchor(modeCancelButton.Rt, ContextY));
        }

        private void BuildTimeDock()
        {
            Image dock = UiKit.Flat("TimeDock", chrome, Theme.Clear);
            MineArt.ShiftPlate(dock.transform);
            float speedX = TimeInset + TimeButton + Theme.S8;
            float width = speedX + SpeedButtonWidth + TimeInset;
            timeDock = dock.rectTransform;
            UiKit.Place(timeDock, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-Theme.Edge, Theme.Edge), new Vector2(width, TimeDockHeight));
            UiKit.OwnCanvas(timeDock, true);
            pauseButton = UiKit.IconButton(dock.transform, UiKit.Ic("pause"), TimeButton, ButtonKind.Secondary, () => host.TogglePause());
            MineArt.ShiftButton(pauseButton);
            pauseButton.SetSelectedColors(Theme.Amber, Theme.OnAmber);
            UiKit.TopLeft(pauseButton.Rt, TimeInset, TimeInset, TimeButton, TimeButton);
            pauseTip = pauseButton.Tip(loc.T("tip.pause"), "P").At(TipSide.Above).Against(TipAnchor(pauseButton.Rt, TimeInset));
            speedButton = UiKit.Button(dock.transform, UiKit.Ic("speed"), "×1", Theme.F18, ButtonKind.Secondary, OpenSpeedMenu);
            MineArt.ShiftButton(speedButton);
            speedButton.SetSelectedColors(Theme.Amber, Theme.OnAmber);
            speedButton.Label.fontStyle = FontStyle.Bold;
            UiKit.TopLeft(speedButton.Rt, speedX, TimeInset, SpeedButtonWidth, TimeButton);
            speedTip = speedButton.Tip(loc.T("tip.speed")).At(TipSide.Above).Against(TipAnchor(speedButton.Rt, TimeInset));
            speedTip.Provider = this;
            // Paused: said once more at the top centre, where the eye is not on the dock.
            Image chip = UiKit.Flat("Paused", chrome, Theme.Clear);
            MineArt.ShiftPlate(chip.transform);
            chip.raycastTarget = false;
            pauseChip = chip.rectTransform;
            Image icon = UiKit.Icon(chip.transform, UiKit.Ic("pause"), Theme.IconInline, Theme.Bone);
            UiKit.TopLeft(icon.rectTransform, ChipPad, (ChipHeight - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
            Text word = UiKit.Lift(UiKit.Bold(chip.transform, loc.T("hud.paused"), Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
            float wordWidth = TextWidth(word);
            UiKit.TopLeft(word.rectTransform, ChipPad + Theme.IconInline + ChipGap, 0f, wordWidth, ChipHeight);
            UiKit.Place(pauseChip, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -Theme.Edge), new Vector2(ChipPad + Theme.IconInline + ChipGap + wordWidth + ChipPad, ChipHeight));
            // Own canvas and group: it fades, and nothing else on the root canvas should re-batch for that.
            UiKit.OwnCanvas(pauseChip, false);
            pauseGroup = chip.gameObject.AddComponent<CanvasGroup>();
            pauseGroup.alpha = 0f;
            pauseGroup.blocksRaycasts = false;
            pauseGroup.interactable = false;
        }

        /// <summary>The frame along the screen edge, under the HUD blocks, in the colour of the tool in hand.</summary>
        private void BuildModeFrame()
        {
            frameLayer = UiKit.Rect("ModeFrame", root);
            UiKit.Stretch(frameLayer, 0, 0, 0, 0);
            UiKit.OwnCanvas(frameLayer, false);
            // The group rests below 1 so that a tool change can flash it brighter without a second image.
            RectTransform band = UiKit.Rect("Band", frameLayer);
            UiKit.Stretch(band, 0, 0, 0, 0);
            frameGroup = band.gameObject.AddComponent<CanvasGroup>();
            frameGroup.blocksRaycasts = false;
            frameGroup.interactable = false;
            frameGroup.alpha = FrameRest;
            modeFrame = UiKit.EdgeFrame(band);
            modeFrame.canvasRenderer.SetColor(FrameColor(InteractionMode.Normal, false));
            // The dark line lies on the third pixel from the edge, right inside the band's solid 2 px; outside the
            // group, so it does not flash with the band.
            for (int i = 0; i < frameLines.Length; i++)
            {
                Image line = UiKit.Flat("Line", frameLayer, Color.white);
                line.raycastTarget = false;
                line.canvasRenderer.SetColor(FrameLineColor(InteractionMode.Normal));
                frameLines[i] = line;
            }
            UiKit.TopStrip(frameLines[0].rectTransform, 2f, 2f, 2f, 1f);
            UiKit.BottomStrip(frameLines[1].rectTransform, 2f, 2f, 2f, 1f);
            RectTransform l = frameLines[2].rectTransform;
            l.anchorMin = Vector2.zero;
            l.anchorMax = new Vector2(0f, 1f);
            l.offsetMin = new Vector2(2f, 3f);
            l.offsetMax = new Vector2(3f, -3f);
            RectTransform r = frameLines[3].rectTransform;
            r.anchorMin = new Vector2(1f, 0f);
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(-3f, 3f);
            r.offsetMax = new Vector2(-2f, -3f);
        }

        /// <summary>The inner line is there for the normal view only (E13), paused or not.</summary>
        private static Color FrameLineColor(InteractionMode mode)
        {
            return mode == InteractionMode.Normal ? FrameLine : Theme.Alpha(FrameLine, 0f);
        }

        /// <summary>
        /// The frame per tool at the strength the design names (quiet 0.22 for the normal view, 0.50 build and demolish,
        /// 0.30 paused), as the eye sees it on unlit rock.
        /// </summary>
        private static Color FrameColor(InteractionMode mode, bool paused)
        {
            if (paused)
            { return FrameTint(Theme.Bone, 0.30f); }
            switch (mode)
            {
                case InteractionMode.BuildOutpost:
                    return FrameTint(Theme.ModeBuild, 0.50f);
                case InteractionMode.Demolish:
                    return FrameTint(Theme.ModeDemolish, 0.50f);
                default:
                    return FrameTint(Theme.ModeSelect, 0.22f);
            }
        }

        /// <summary>Design alpha to the alpha that looks like it under linear blending, over the group's resting alpha.</summary>
        private static Color FrameTint(Color c, float designAlpha)
        {
            c.a = Mathf.Min(1f, Mathf.Pow(designAlpha, 2.2f) / FrameRest);
            return c;
        }

        public void OpenSpeedMenu()
        {
            ClosePopovers();
            Menu.Begin();
            // x1 up to what the game speed skill has unlocked (x10 at most); faster ones are developer tools.
            int top = w.UnlockedSpeed;
            for (int i = 1; i <= top; i++)
            {
                float s = i;
                Menu.Add(null, "×" + i.ToString(CultureInfo.InvariantCulture), () => SetPlayerSpeed(s), true, Mathf.Abs(host.SpeedMultiplier - s) < 0.01f, false);
            }
            // Against the dock, not the button: the menu's edge lines up with the dock's.
            Menu.Show(timeDock, 120f, true, speedButton);
        }

        /// <summary>
        /// A speed from the time dock (x1 up to the unlocked one are part of the game; anything faster, from Settings >
        /// Developer tools or the editor's DevTest menu, is booked as developer use by the host).
        /// </summary>
        private void SetPlayerSpeed(float speed)
        {
            float previous = host.SpeedMultiplier;
            host.SetSpeed(speed);
            if (host.SpeedMultiplier != previous) MineAudio.Cue("toggle", .72f);
            slowTimer = 0f;
        }

        // ------------------------------------------------------------------ update

        /// <summary>
        /// Every frame, and nearly always nothing but comparisons: the tool or the pause state changed (dock, frame), or the
        /// hint line has something else to say.
        /// </summary>
        private void UpdateMode()
        {
            InteractionMode mode = host.Mode;
            bool paused = host.IsPaused;
            if ((!modeShown || mode != shownMode) && Refused(mode))
            {
                host.SetMode(InteractionMode.Normal);
                mode = host.Mode;
            }
            if (!modeShown || mode != shownMode)
            {
                bool first = !modeShown;
                modeShown = true;
                shownMode = mode;
                ApplyMode(mode, first);
                ApplyFrame(mode, paused, first, !first);
            }
            else if (paused != framePaused)
            {
                ApplyFrame(mode, paused, false, false);
            }
            UpdateHint(mode);
        }

        private static string BuildGlyph(InteractionMode mode)
        {
            return "outpost";
        }

        /// <summary>
        /// A tool that is not unlocked yet, whoever asked for it (a key, a script, a sheet): an outpost before
        /// its upgrade. The HUD puts the normal view back.
        /// </summary>
        private bool Refused(InteractionMode mode)
        {
            switch (mode)
            {
                case InteractionMode.BuildOutpost:
                    return w.Upgrades.Level("build.outpost") <= 0;
                default:
                    return false;
            }
        }

        /// <summary>The dock shows the build tool in hand and fades in (110 ms) or out (90 ms); it takes clicks from the first frame.</summary>
        private void ApplyMode(InteractionMode mode, bool instant)
        {
            bool build = IsBuildMode(mode);
            if (build)
            {
                bool demolish = mode == InteractionMode.Demolish;
                buildIcon.sprite = UiKit.Ic(demolish ? "demolish" : BuildGlyph(mode), Theme.IconInline);
                buildIcon.color = demolish ? Theme.ModeDemolish : Theme.ModeBuild;
                buildName.text = loc.T("mode.name." + mode);
                float nameWidth = TextWidth(buildName);
                float x = ChipPad + Theme.IconInline + ChipGap;
                UiKit.TopLeft(buildName.rectTransform, x, 0f, nameWidth, ActionHeight);
                UiKit.TopLeft(modeCancelButton.Rt, x + nameWidth + ChipGap, 0f, ActionHeight, ActionHeight);
                buildChipWidth = x + nameWidth + ChipGap + ActionHeight;
                buildChip.sizeDelta = new Vector2(buildChipWidth, ActionHeight);
                toolDockWidth = buildChipWidth + 2f * ToolInset;
                UiKit.Place(toolDock, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(-toolDockWidth * 0.5f, 0f), new Vector2(toolDockWidth, ToolDockHeight));
                toolFrame.SetSize(new Vector2(toolDockWidth, ToolDockHeight), 0f);
            }
            if (toolGroup.blocksRaycasts == build && !instant)
            { return; }
            toolGroup.blocksRaycasts = build;
            toolGroup.interactable = build;
            UiMotion.Alpha(toolGroup, build ? 1f : 0f, instant ? 0f : (build ? ContextFade : ContextOut), Ease.OutCubic);
        }

        /// <summary>
        /// A change of tool: the frame is the new tool's colour from that frame on, and it is that colour which
        /// flashes (220 ms) and settles. Pausing and resuming cross-fade (150 ms) with no flash.
        /// </summary>
        private void ApplyFrame(InteractionMode mode, bool paused, bool instant, bool pulse)
        {
            framePaused = paused;
            UiMotion.Tint(modeFrame.canvasRenderer, FrameColor(mode, paused), instant || pulse ? 0f : FrameFade, Ease.Linear);
            for (int i = 0; i < frameLines.Length; i++)
            {
                UiMotion.Tint(frameLines[i].canvasRenderer, FrameLineColor(mode), instant || pulse ? 0f : FrameFade, Ease.Linear);
            }
            if (pulse)
            {
                frameGroup.alpha = 1f;
                UiMotion.Alpha(frameGroup, FrameRest, FramePulse, Ease.OutCubic);
            }
        }

        /// <summary>
        /// The hint line: the host's sentence in the build tools, nothing in the normal view. Compared by content every
        /// frame, written only when it reads differently.
        /// </summary>
        private void UpdateHint(InteractionMode mode)
        {
            string wanted = null;
            if (mode != InteractionMode.Normal)
            {
                string raw = host.ModeHint;
                if (!string.Equals(raw, hintRaw))
                {
                    // The host's sentence in the interface's number format (no ".00", no empty part).
                    hintRaw = raw;
                    hintClean = UiFmt.Clean(raw);
                }
                wanted = hintClean;
            }
            bool show = !string.IsNullOrEmpty(wanted);
            if (show && !string.Equals(wanted, shownHint))
            {
                WriteHint(wanted, mode);
            }
            // The close button's tooltip takes the line's place while it is up (E14): one instruction at a time there.
            if (ReferenceEquals(UiTooltip.Showing, cancelTip))
            {
                show = false;
            }
            if (show == hintVisible)
            { return; }
            hintVisible = show;
            UiMotion.Alpha(hintGroup, show ? 1f : 0f, show ? 0.12f : 0.09f, Ease.OutCubic);
        }

        /// <summary>
        /// A new sentence on the hint line. Another tool's sentence while the line is up: the two faces cross-fade and the
        /// line takes its new width over 120 ms (H6). The same tool's sentence with a new number (a lift's length under the
        /// pointer) is written in place; a line coming up takes it at once (its group fades in).
        /// </summary>
        private void WriteHint(string wanted, InteractionMode mode)
        {
            bool up = hintVisible && shownHint != null && hintGroup.alpha > 0.01f;
            bool swap = up && mode != hintMode;
            hintMode = mode;
            shownHint = wanted;
            // Width in steps of 16: a number that changes under the pointer does not make the chip twitch.
            float width = Mathf.Min(hintMaxWidth, Mathf.Ceil((MeasureText(hintText, wanted) + 2f * Theme.S12) / 16f) * 16f);
            if (!swap)
            {
                if (!up)
                {
                    UiMotion.Tint(hintTexts[1 - hintFace].canvasRenderer, Theme.Alpha(Theme.Mid, 0f), 0f);
                    UiMotion.Tint(hintText.canvasRenderer, Theme.Mid, 0f);
                }
                hintText.text = wanted;
                hintFrame.SetSize(new Vector2(width, HintHeight), 0f);
                return;
            }
            UiMotion.Tint(hintText.canvasRenderer, Theme.Alpha(Theme.Mid, 0f), HintOut, Ease.OutCubic);
            hintFace = 1 - hintFace;
            hintText = hintTexts[hintFace];
            hintText.text = wanted;
            hintText.canvasRenderer.SetColor(Theme.Alpha(Theme.Mid, 0f));
            UiMotion.Tint(hintText.canvasRenderer, Theme.Mid, HintIn, Ease.OutCubic, HintInDelay);
            hintFrame.SetSize(new Vector2(width, HintHeight), HintIn, width >= hintFrame.Size.x ? Ease.OutCubic : Ease.InCubic);
        }

        /// <summary>Ten times a second: pause and speed, and where the "paused" chip sits.</summary>
        private void UpdateTimeDock()
        {
            int paused = host.IsPaused ? 1 : 0;
            if (paused != shownPaused)
            {
                bool first = shownPaused < 0;
                shownPaused = paused;
                pauseButton.SetIcon(UiKit.Ic(paused == 1 ? "play" : "pause"));
                pauseButton.SetSelected(paused == 1);
                pauseTip.Title = loc.T(paused == 1 ? "tip.resume" : "tip.pause");
                UiMotion.Alpha(pauseGroup, paused == 1 ? 1f : 0f, first ? 0f : 0.12f);
            }
            float speed = host.SpeedMultiplier;
            if (Mathf.Abs(speed - shownSpeed) >= 0.001f)
            {
                shownSpeed = speed;
                speedButton.SetText("×" + speed.ToString("0.#", CultureInfo.InvariantCulture));
            }
            // Lit while the game runs faster than x1, and while its own menu is open.
            int lit = speed > 1.01f || (Menu.IsOpen && ReferenceEquals(Menu.Owner, speedButton)) ? 1 : 0;
            if (lit != speedLit)
            {
                speedLit = lit;
                speedButton.SetSelected(lit == 1, true);
            }
        }

        /// <summary>
        /// Every frame, one comparison: the "paused" chip stays under the tutorial card while that is up (both are
        /// top-centre) and clear of an open sheet like the card. It follows the card's size and place over 120 ms:
        /// down fast at first (the card grows over it), up slowly at first (the card's leaving words are gone by then).
        /// </summary>
        private void PlacePauseChip()
        {
            Vector2 at = Front.CardVisible ? Front.CardSpot + new Vector2(0f, -(Front.CardHeightNow + Theme.S8)) : new Vector2(TopCentreShift(pauseChip.sizeDelta.x), -Theme.Edge);
            if (w.StageRules && !Front.CardVisible) at = Front.StagePausePosition;
            if (at == pauseChipAt)
            { return; }
            bool first = pauseChipAt.y > 0f;
            bool up = at.y > pauseChipAt.y;
            pauseChipAt = at;
            UiMotion.Pos(pauseChip, at, first || pauseGroup.alpha <= 0f ? 0f : 0.12f, up ? Ease.InCubic : Ease.OutCubic);
        }

        private void FillSpeedTip()
        {
            float speed = host.SpeedMultiplier;
            if (speed == tipSpeed)
            { return; }
            tipSpeed = speed;
            speedTip.Desc = loc.F("tip.speed_now", speed.ToString("0.#", CultureInfo.InvariantCulture));
        }
    }
}
