using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// My miner, bottom-left: portrait (click = find me; its tooltip says what my miner is doing), stamina and cargo as
    /// two bars, and three buttons: walk and sell (it carries what the pack is worth), instant return (always there, a
    /// labelled chip until it is bought), details. Numbers are in the tooltip of the bars; tool and depths in the details
    /// panel above. Only something wrong (blocked, trapped, a pack too small) is said on the screen, in a small chip
    /// above the capsule.
    /// </summary>
    public sealed partial class HudController
    {
        /// <summary>
        /// The bottom row is one height (critique round 2, H12): capsule, tool switch and time dock are 56 high with
        /// their icons on one centre line; the portrait and the buttons are 40. The width is what the parts need
        /// (critique round 3, E4): 8 | portrait 40 | 12 | icon 16 + 2 + bars 160 | 12 | sell up to 86 | 4 | return (40,
        /// or its chip while locked) | 4 | details 40 | 8.
        /// </summary>
        private const float CapsuleHeight = 64f;
        private const float CapsuleButton = 40f;
        private const float CapsuleInset = (CapsuleHeight - CapsuleButton) * 0.5f;
        private const float PortraitSize = 40f;
        private const float BarsX = CapsuleInset + PortraitSize + Theme.S12;
        private const float BarWidth = 220f;
        private const float SellMaxWidth = 112f;
        /// <summary>The sell button grows to the left from here; the return and the details follow it.</summary>
        private const float SellRight = BarsX + 18f + BarWidth + Theme.S12 + SellMaxWidth;
        private const float RecallX = SellRight + 4f;
        /// <summary>The return's glyph, 10 px in from its left edge: the same place in the chip and in the bought button.</summary>
        private const float RecallGlyphX = 10f;
        private const float DetailRow = 28f;
        /// <summary>The details panel keeps one width whatever the capsule's.</summary>
        private const float DetailWidth = 420f;
        private const float RescueIn = 0.12f;
        /// <summary>The rescue button leaves in 90 ms, shrinking to 0.92 and fading on its one group, slow at first (E12).</summary>
        private const float RescueOut = 0.09f;
        private const float RescueOutScale = 0.92f;
        /// <summary>The return bought: the chip becomes the button and the capsule takes its new width over 160 ms (E10).</summary>
        private const float CapsuleReflow = 0.16f;
        /// <summary>The chip's words go in 40 ms; then the details button and the capsule's end slide over where they were.</summary>
        private const float RecallWordsOut = 0.04f;
        // Something wrong with my miner (E1): a 24 px chip 6 px above the capsule, level with the bars, that fades in rising 4 px.
        private const float StateChipHeight = 24f;
        private const float StateChipGap = 6f;
        private const float StateChipTime = 0.12f;
        private const float StateChipRise = 4f;
        /// <summary>From this fill on the pack asks to be sold: the bar flashes once and the sell button turns amber.</summary>
        private const float PackAlmostFull = 0.9f;
        /// <summary>
        /// The sell button turning into the amber main action (critique round 4, H7: it went solid in one frame): its fill
        /// comes up from nothing and its words and glyph change colour over 160 ms while it swells 0.92 -> 1.04 -> 1.
        /// </summary>
        private const float SellTurn = 0.16f;
        private const float SellTurnFrom = 0.92f;
        /// <summary>The return just bought, the first time only: it swells to 1.12 and back in 300 ms, a Positive ring fades in 400 ms (M15).</summary>
        private const float RecallPopTime = 0.3f;
        private const float RecallPopScale = 0.12f;
        private const float RecallRingTime = 0.4f;
        // G on the bought return plays the button's own press (critique round 3, C8): 0.92 in 60 ms, back with the usual
        // release, and a Bone flash of its fill fading in 120 ms.
        private const float RecallEchoDown = 0.06f;
        private const float RecallEchoScale = 0.92f;
        private const float RecallEchoFlash = 0.12f;
        private static readonly Color RecallFlash = Theme.Seen(Theme.Bone, 0.4f);
        // The locked return's glyph at 45 % (65 % under the pointer), as on every locked control (A2).
        private static readonly Color RecallGlyphOff = Theme.Seen(Theme.Bone, 0.45f);
        private static readonly Color RecallGlyphOffHover = Theme.Seen(Theme.Bone, 0.65f);

        private float capsuleWidth = 420f;
        private float recallChipWidth;
        private RectTransform capsule;
        private Canvas capsuleCanvas;
        private UiKit.Frame capsuleFrame;
        private UiKit.UiButton portraitButton;
        private UiTip portraitTip;
        private UiKit.Bar staminaBar;
        private UiKit.Bar cargoBar;
        private Text energyValue, loadValue;
        private int energyShown = -1, loadShown = -1;
        private UiTip barsTip;
        private UiKit.UiButton sellButton;
        private UiTip sellTip;
        private UiKit.UiButton recallButton;
        private UiTip recallTip;
        private CanvasGroup recallLockedGroup;
        private Text recallWord;
        private Text recallPrice;
        private Image recallDot;
        private Image recallRing;
        private UiKit.Frame recallFace;
        private CanvasGroup recallFaceGroup;
        private float recallPopAt = -1f;
        private float recallEchoAt = -1f;
        private int recallClickFrame = -1;
        private int recallAffordShown = -1;
        private Action hideRecallRing;
        private UiKit.UiButton detailButton;
        private RectTransform rescueRoot;
        private CanvasGroup rescueGroup;
        private UiKit.UiButton rescueButton;
        private readonly UiMotion.Nudge rescueNudge = new UiMotion.Nudge();
        private float rescueWidth;
        private Action hideRescue;
        private Action openRecallUpgrade;
        private Action openAutoSellUpgrade;
        private RectTransform stateChip;
        private CanvasGroup stateGroup;
        private Text stateText;
        private Action hideStateChip;
        private int stateTrouble = -1;

        private UiPopover detailPop;
        private Text detailToolName;
        private Text detailToolSpec;
        private Text detailDepth;
        private Text detailReached;
        private UiKit.UiButton autoSellButton;
        private UiTip autoSellTip;
        private UiKit.Toggle autoSwitch;
        private Text autoSellPrice;

        private int lastRecallState = -2;
        private int lastAutoState = -2;
        private int lastPackFull = -1;
        private int lastSellState = -1;
        private long sellGrams = -1;
        private string sellQuote;
        private static readonly string SellNothing = UiFmt.Money(0);
        private float sellWidth = -1f;
        private int lastRescue = -1;
        private long portraitTipKey = long.MinValue;
        private int tipStamina = -1;
        private int tipMaxStamina = -1;
        private long tipBagGrams = -1;
        private long tipBagCapacity = -1;
        private long tipQuoteGrams = -1;
        private ToolDef lastDetailTool;
        private int lastDetailRange = -1;
        private int lastDetailPower = -1;
        private float lastDetailRate = -1f;
        private long lastDetailDepth = long.MinValue;
        private long lastDetailReached = long.MinValue;
        private static readonly Color CargoFlash = Color.Lerp(Theme.Amber, Color.white, 0.7f);
        /// <summary>The portrait under the pointer: Bone at a design 18 % over the face (H2).</summary>
        private static readonly Color PortraitWash = Theme.Seen(Theme.Bone, 0.18f);

        private void BuildCapsule()
        {
            // A clear raycast target as wide as the capsule is (named so: the PlayMode test right-clicks it), under a
            // face that takes a new width with moves and scales only (UiKit.Frame).
            Image hit = UiKit.Flat("Capsule", chrome, Theme.Clear);
            capsule = hit.rectTransform;
            UiKit.Place(capsule, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(Theme.Edge, Theme.Edge), new Vector2(capsuleWidth, CapsuleHeight));
            // Own canvas: the bars move several times a second.
            capsuleCanvas = UiKit.OwnCanvas(capsule, true);
            // The HUD edge and highlight (H4): on the night sky the Hairline alone left no shape.
            capsuleFrame = UiKit.MakeFrame(capsule, 8, Theme.Ink800, Theme.Clear, false, Theme.Clear);
            MineArt.Trim(capsule);
            // The return's chip: glyph, "귀환" and the price (A2); its words measured before anything is placed.
            recallWord = UiKit.Lift(UiKit.Line(capsule, loc.T("hud.recall_word"), Theme.F13, Theme.Mid, TextAnchor.MiddleLeft));
            recallPrice = UiKit.Lift(UiKit.Bold(capsule, UiFmt.Money(w.Upgrades.NextCost(w.Defs.GetUpgrade("player.recall"))), Theme.F15, Theme.Amber, TextAnchor.MiddleLeft));
            recallPrice.horizontalOverflow = HorizontalWrapMode.Overflow;
            recallChipWidth = RecallGlyphX + Theme.IconInline + Theme.S12 + TextWidth(recallWord) + 6f + TextWidth(recallPrice) + Theme.S12;
            // Portrait in a disc: the button that brings the view back to my miner.
            portraitButton = UiKit.Blank(capsule, ButtonKind.Secondary, () => host.CameraCtl.ReturnToPlayer());
            portraitButton.Bg.sprite = MineArt.Key;
            UiKit.TopLeft(portraitButton.Rt, CapsuleInset, CapsuleInset, PortraitSize, PortraitSize);
            MinerPortrait.Place(portraitButton.Rt, 0, new Vector2(.5f, 0), new Vector2(0, 3), 1, 33);
            // What the portrait does is said by its tooltip ("내 광부에게 카메라 이동 V") and a light wash over the disc under the
            // pointer (critique round 4, H2: the crosshair badge at its corner read as a "+").
            Image wash = UiKit.Pill("Hover", portraitButton.Rt, Color.white);
            wash.sprite = MineArt.Small;
            wash.raycastTarget = false;
            UiKit.Stretch(wash.rectTransform, 0, 0, 0, 0);
            wash.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            portraitButton.Rt.gameObject.AddComponent<UiHoverTint>().Init(wash, Theme.Alpha(PortraitWash, 0f), PortraitWash, null);
            // Its tooltip also says what my miner is doing ("판매하러 이동 중 · 예약 3"): the line left the capsule (E1).
            portraitTip = portraitButton.Tip(loc.T("tip.locate"), GameKeys.LabelOf(GameAction.FocusPlayer)).At(TipSide.Above).Against(TipAnchor(portraitButton.Rt, CapsuleInset));
            portraitTip.Provider = this;
            // Bar icons: the 16 px tier, centred on their bars; the two rows centred in the capsule.
            Image heart = UiKit.Icon(capsule, UiKit.Ic("heart"), Theme.IconSmall, Theme.Positive);
            UiKit.TopLeft(heart.rectTransform, BarsX, 12f, Theme.IconSmall, Theme.IconSmall);
            staminaBar = UiKit.MakeBar(capsule, Theme.Positive);
            UiKit.TopLeft(UiKit.BarRect(staminaBar), BarsX + 22f, 14f, BarWidth - 64f, 12f);
            energyValue = UiKit.Line(capsule, "", Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
            UiKit.TopLeft(energyValue.rectTransform, BarsX + BarWidth - 42f, 9f, 60f, 22f);
            // The backpack in Mid: Amber is money (I4), and a bag in Amber beside "$" read as a money bag.
            Image pack = UiKit.Icon(capsule, UiKit.Ic("backpack"), Theme.IconSmall, Theme.Mid);
            UiKit.TopLeft(pack.rectTransform, BarsX, 36f, Theme.IconSmall, Theme.IconSmall);
            // White fill tinted through its renderer, so the "almost full" flash can go brighter than amber.
            cargoBar = UiKit.MakeBar(capsule, Color.white);
            UiKit.TopLeft(UiKit.BarRect(cargoBar), BarsX + 22f, 38f, BarWidth - 64f, 12f);
            loadValue = UiKit.Line(capsule, "", Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
            UiKit.TopLeft(loadValue.rectTransform, BarsX + BarWidth - 42f, 33f, 60f, 22f);
            cargoBar.FillImage.canvasRenderer.SetColor(Theme.Amber);
            // The numbers behind the bars: one tooltip over the whole block.
            Image bars = UiKit.Flat("BarsHit", capsule, Theme.Clear);
            UiKit.TopLeft(bars.rectTransform, BarsX - 4f, 4f, BarWidth + 26f, CapsuleHeight - 8f);
            barsTip = UiTip.Set(bars.gameObject, loc.T("hud.my_miner")).At(TipSide.Above).Against(TipAnchor(bars.rectTransform, 4f));
            barsTip.Provider = this;
            BuildRecall();
            detailButton = CapsuleIcon("chevron_down", RecallX + recallChipWidth + 4f, TogglePlayerDetail);
            detailButton.Tip(loc.T("tip.detail"), null, loc.T("tip.detail_desc")).At(TipSide.Above).Against(TipAnchor(detailButton.Rt, CapsuleInset));
            // Selling is the core of the loop: with ore in the pack the button says what it will bring ("$46"), and
            // from 90 % on it is the amber main action. Empty, it is a dim glyph with "$0" in Low. It grows to the left; the
            // bars end before it.
            sellButton = UiKit.Button(capsule, UiKit.Ic("sell"), "", Theme.F18, ButtonKind.Ghost, () => w.Player.IssueSell(w, null));
            HorizontalLayoutGroup sellRow = sellButton.Rt.GetComponent<HorizontalLayoutGroup>();
            sellRow.padding = new RectOffset(8, 8, 0, 0);
            sellRow.spacing = 6;
            sellButton.Label.fontStyle = FontStyle.Bold;
            UiKit.TopLeft(sellButton.Rt, SellRight - CapsuleButton, CapsuleInset, CapsuleButton, CapsuleButton);
            sellTip = sellButton.Tip(loc.T("tip.sell"), null, loc.T("tip.sell_desc")).At(TipSide.Above).Against(TipAnchor(sellButton.Rt, CapsuleInset));
            sellTip.Provider = this;
            BuildRescue();
            BuildStateChip();
            // The width of the state it starts in, at once.
            // Stage rules have no paid return: the capsule takes its narrow form and the button is not there.
            lastRecallState = w.StageRules || w.Player.RecallUnlocked ? 0 : -1;
            ShowRecallState(lastRecallState < 0, false);
            if (w.StageRules)
            {
                recallButton.Rt.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// The instant return, always on the capsule. Until it is bought it is a chip that says what it is and costs
        /// (critique round 3, A2): its glyph at 45 % with the lock at the glyph's corner, "귀환" 13 Mid and "$1,200" 15
        /// bold Amber; a click leads to the upgrade row that sells it, and a 6 px Amber dot says when it can be paid. Its
        /// tooltip says it is bought once, free after, with no waiting time. Bought: the plain icon button (G), announced
        /// once (M15) while the chip shrinks into it (E10).
        /// </summary>
        private void BuildRecall()
        {
            // The chip's face while it shrinks into the button: under the button, seen only during that move.
            RectTransform faceRoot = UiKit.Rect("RecallFace", capsule);
            UiKit.TopLeft(faceRoot, RecallX, CapsuleInset, recallChipWidth, CapsuleButton);
            recallFaceGroup = faceRoot.gameObject.AddComponent<CanvasGroup>();
            recallFaceGroup.alpha = 0f;
            recallFaceGroup.blocksRaycasts = false;
            recallFaceGroup.interactable = false;
            recallFace = UiKit.MakeFrame(faceRoot, 8, Theme.ControlFill, false, false);
            recallFace.SetSize(new Vector2(recallChipWidth, CapsuleButton), 0f);
            recallButton = UiKit.IconButton(capsule, UiKit.Ic("recall"), CapsuleButton, Theme.IconInline, ButtonKind.Ghost, RecallClicked);
            UiKit.TopLeft(recallButton.Rt, RecallX, CapsuleInset, CapsuleButton, CapsuleButton);
            UiKit.Place(recallButton.Icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(RecallGlyphX + Theme.IconInline * 0.5f, 0f), new Vector2(Theme.IconInline, Theme.IconInline));
            recallTip = recallButton.Tip(loc.T("up.player.recall"), "G", loc.T("tip.recall_desc")).At(TipSide.Above).Against(TipAnchor(recallButton.Rt, CapsuleInset));
            openRecallUpgrade = OpenRecallUpgrade;
            // What the chip says beside the glyph, on one group that fades when it is bought. Its own width, from the
            // chip's left edge, so it stays where it is while the button narrows under it.
            RectTransform parts = UiKit.Rect("Locked", recallButton.Rt);
            UiKit.Place(parts, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(recallChipWidth, CapsuleButton));
            recallLockedGroup = parts.gameObject.AddComponent<CanvasGroup>();
            recallLockedGroup.blocksRaycasts = false;
            recallLockedGroup.interactable = false;
            float x = RecallGlyphX + Theme.IconInline + Theme.S12;
            recallWord.transform.SetParent(parts, false);
            UiKit.TopLeft(recallWord.rectTransform, x, 0f, TextWidth(recallWord), CapsuleButton);
            x += TextWidth(recallWord) + 6f;
            recallPrice.transform.SetParent(parts, false);
            UiKit.TopLeft(recallPrice.rectTransform, x, 0f, TextWidth(recallPrice), CapsuleButton);
            // The lock at the glyph's corner with its 2 px ring (B4), as on every locked control.
            Image ring = UiKit.Pill("Lock", parts, Theme.Ink800Solid);
            ring.sprite = UiKit.CircleSprite;
            ring.type = Image.Type.Simple;
            ring.raycastTarget = false;
            UiKit.PlaceAtGlyph(ring.rectTransform, parts, new Vector2(RecallGlyphX + Theme.IconInline * 0.5f - recallChipWidth * 0.5f, 0f), Theme.IconInline, Theme.IconSmall, Theme.IconSmall);
            Image lockGlyph = UiKit.Icon(ring.transform, UiKit.Ic("lock", Theme.IconSmall), Theme.IconSmall, Theme.Mid);
            UiKit.Center(lockGlyph.rectTransform, 0f, 0f, Theme.IconSmall, Theme.IconSmall);
            recallDot = UiKit.Pill("Affordable", parts, Theme.Amber);
            recallDot.sprite = UiKit.CircleSprite;
            recallDot.type = Image.Type.Simple;
            recallDot.raycastTarget = false;
            UiKit.Place(recallDot.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-4f, -4f), new Vector2(6f, 6f));
            recallDot.gameObject.SetActive(false);
            // The ring that answers the purchase, round the plain button, behind nothing: it only fades.
            recallRing = UiKit.Flat("Bought", capsule, Color.white);
            Sprite bought = cat.Sprite("UIComponents/Ring44.png");
            if (bought != null)
            {
                recallRing.sprite = bought;
                recallRing.type = Image.Type.Simple;
            }
            recallRing.raycastTarget = false;
            UiKit.Place(recallRing.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(RecallX + CapsuleButton * 0.5f, -CapsuleHeight * 0.5f), new Vector2(44f, 44f));
            recallRing.gameObject.SetActive(false);
            hideRecallRing = HideRecallRing;
        }

        /// <summary>Locked, the chip leads to the upgrade row that sells the return; bought, it is the return.</summary>
        private void RecallClicked()
        {
            if (!w.Player.RecallUnlocked)
            {
                OpenRecallUpgrade();
                return;
            }
            recallClickFrame = Time.frameCount;
            host.RecallPlayer();
        }

        /// <summary>The return was used. By the key (not this button, which shows its own press): the button answers as if pressed.</summary>
        private void EchoRecall()
        {
            if (recallClickFrame == Time.frameCount || !recallButton.Rt.gameObject.activeInHierarchy)
            { return; }
            recallEchoAt = UiTime.Now;
            recallButton.Bg.canvasRenderer.SetColor(RecallFlash);
            UiMotion.Tint(recallButton.Bg.canvasRenderer, Theme.Alpha(Theme.HoverFill, 0f), RecallEchoFlash, Ease.OutCubic);
            UiMotion.SnapScaleCentred(recallButton.Rt, recallButton.Nudge, 1f);
        }

        /// <summary>
        /// The chip while locked, the icon button once bought: kind, content, its width and the capsule's. bought: it
        /// was bought just now (not loaded so). Then it moves from this frame (E10): the chip's face shrinks into the
        /// button and fades (160 ms), its words fade (40 ms), the button swells once with its ring (M15); the capsule's
        /// right end and the details button slide in over 160 ms once the words are gone.
        /// </summary>
        private void ShowRecallState(bool locked, bool bought)
        {
            float width = locked ? recallChipWidth : CapsuleButton;
            recallButton.SetKind(locked ? ButtonKind.Secondary : ButtonKind.Ghost);
            if (locked)
            {
                recallButton.SetFg(RecallGlyphOff, RecallGlyphOffHover);
            }
            else
            {
                recallButton.ClearFg();
            }
            // The look changes at once: for the move the chip's own face takes over its picture.
            recallButton.Apply();
            UiKit.TopLeft(recallButton.Rt, RecallX, CapsuleInset, width, CapsuleButton);
            UiMotion.Alpha(recallLockedGroup, locked ? 1f : 0f, bought ? RecallWordsOut : 0f, Ease.OutCubic);
            recallAffordShown = -1;
            LayoutCapsule(RecallX + width + 4f + CapsuleButton + Theme.S8, bought ? CapsuleReflow : 0f, bought ? RecallWordsOut : 0f);
            if (locked)
            {
                recallFace.SetSize(new Vector2(recallChipWidth, CapsuleButton), 0f);
                recallFaceGroup.alpha = 0f;
                string price = UiFmt.Money(w.Upgrades.NextCost(w.Defs.GetUpgrade("player.recall")));
                recallPrice.text = price;
                recallTip.Desc = loc.T("tip.recall_desc") + "\n" + loc.T("tip.recall_once");
                recallTip.SetLockedPrice(price, loc.T("tip.recall_where"));
                return;
            }
            recallDot.gameObject.SetActive(false);
            recallTip.Desc = loc.T("tip.recall_desc");
            recallTip.SetLocked(null);
            if (!bought)
            { return; }
            // Full at first, gone at the end: the shrink is what is seen.
            UiMotion.Stop(recallFaceGroup);
            recallFaceGroup.alpha = 1f;
            recallFace.SetSize(new Vector2(CapsuleButton, CapsuleButton), CapsuleReflow);
            UiMotion.Alpha(recallFaceGroup, 0f, CapsuleReflow, Ease.InCubic);
            recallPopAt = UiTime.Now;
            recallRing.gameObject.SetActive(true);
            recallRing.rectTransform.localScale = Vector3.one;
            recallRing.canvasRenderer.SetColor(Theme.Alpha(Theme.Positive, 0.5f));
            UiMotion.Scale(recallRing.rectTransform, 1.3f, RecallRingTime, Ease.OutCubic, 0f, hideRecallRing);
            UiMotion.Tint(recallRing.canvasRenderer, Theme.Alpha(Theme.Positive, 0f), RecallRingTime, Ease.OutCubic);
        }

        /// <summary>The capsule is as wide as its content (E4); the details button rides its right end.</summary>
        private void LayoutCapsule(float width, float time, float delay)
        {
            capsuleWidth = width;
            capsuleFrame.SetSize(new Vector2(width, CapsuleHeight), time, Ease.OutCubic, delay);
            UiMotion.Pos(detailButton.Rt, new Vector2(width - Theme.S8 - CapsuleButton, -CapsuleInset), time, Ease.OutCubic, delay);
            // The hint line may use what is left between the capsule and its mirror image on the right.
            hintMaxWidth = Mathf.Max(320f, LogicalSize.x - 2f * (Theme.Edge + capsuleWidth + Theme.S16));
            shownHint = null;
            if (detailPop != null && detailPop.IsOpen)
            {
                detailPop.Show(capsule, TipSide.Above, DetailGap());
            }
        }

        private void HideRecallRing()
        {
            recallRing.gameObject.SetActive(false);
        }

        /// <summary>
        /// Every frame: the return's state, looked at here and not ten times a second, so its purchase moves the
        /// capsule from the frame it happens (E10); then the swell of the purchase and the key's echo.
        /// </summary>
        private void UpdateRecallPop()
        {
            int recallState = w.StageRules || w.Player.RecallUnlocked ? 0 : -1;
            if (recallState != lastRecallState)
            {
                bool bought = lastRecallState == -1 && recallState == 0;
                lastRecallState = recallState;
                ShowRecallState(recallState < 0, bought);
            }
            if (recallEchoAt >= 0f)
            {
                UpdateRecallEcho();
            }
            if (recallPopAt < 0f)
            { return; }
            float t = (UiTime.Now - recallPopAt) / RecallPopTime;
            if (t >= 1f)
            {
                recallPopAt = -1f;
                UiMotion.SnapScaleCentred(recallButton.Rt, recallButton.Nudge, 1f);
                return;
            }
            UiMotion.SnapScaleCentred(recallButton.Rt, recallButton.Nudge, 1f + RecallPopScale * Mathf.Sin(t * Mathf.PI));
        }

        /// <summary>Every frame of the key's echo: down to 0.92 in 60 ms, then back to 1 with the release overshoot.</summary>
        private void UpdateRecallEcho()
        {
            float t = UiTime.Now - recallEchoAt;
            float scale;
            if (t < RecallEchoDown)
            {
                scale = Mathf.Lerp(1f, RecallEchoScale, UiMotion.Evaluate(Ease.OutCubic, t / RecallEchoDown));
            }
            else if (t < RecallEchoDown + Theme.ReleaseTime)
            {
                scale = Mathf.LerpUnclamped(RecallEchoScale, 1f, UiMotion.Evaluate(Ease.Release, (t - RecallEchoDown) / Theme.ReleaseTime));
            }
            else
            {
                scale = 1f;
                recallEchoAt = -1f;
            }
            UiMotion.SnapScaleCentred(recallButton.Rt, recallButton.Nudge, scale);
        }

        /// <summary>
        /// Only while my miner cannot walk out: a red button right above the capsule (above the details when those are
        /// open; they make room for it). "구조 요청", not another kind of "귀환": the bought return is a different thing.
        /// Its own canvas: it fades in and out.
        /// </summary>
        private void BuildRescue()
        {
            rescueRoot = UiKit.Rect("Rescue", chrome);
            UiKit.OwnCanvas(rescueRoot, true);
            rescueGroup = rescueRoot.gameObject.AddComponent<CanvasGroup>();
            rescueGroup.alpha = 0f;
            rescueGroup.blocksRaycasts = false;
            hideRescue = HideRescue;
            rescueButton = UiKit.Button(rescueRoot, UiKit.Ic("warning"), loc.T("hud.rescue"), Theme.F15, ButtonKind.DangerFill, () => host.EmergencyReturnPlayer());
            UiKit.Stretch(rescueButton.Rt, 0, 0, 0, 0);
            rescueWidth = Theme.S12 + Theme.IconInline + Theme.S8 + TextWidth(rescueButton.Label) + Theme.S12;
            UiKit.Place(rescueRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(Theme.Edge, Theme.Edge + CapsuleHeight + Theme.S8), new Vector2(rescueWidth, ChipHeight));
            rescueButton.Tip(loc.T("hud.rescue"), null, loc.T("tip.rescue_desc")).At(TipSide.Above);
            rescueRoot.gameObject.SetActive(false);
        }

        private void HideRescue()
        {
            if (lastRescue != 1)
            {
                rescueRoot.gameObject.SetActive(false);
                UiMotion.SnapScaleCentred(rescueRoot, rescueNudge, 1f);
            }
        }

        /// <summary>
        /// What is wrong with my miner, only then (E1): a warning glyph and a 13 px word in a 24 px chip, 6 px above the
        /// capsule and level with the bars (beside the rescue button while that is up). Its own canvas: it fades.
        /// </summary>
        private void BuildStateChip()
        {
            Image chip = UiKit.Chip("State", chrome);
            chip.raycastTarget = false;
            stateChip = chip.rectTransform;
            UiKit.Place(stateChip, Vector2.zero, Vector2.zero, Vector2.zero, StateChipRest(), new Vector2(100f, StateChipHeight));
            UiKit.OwnCanvas(stateChip, false);
            stateGroup = chip.gameObject.AddComponent<CanvasGroup>();
            stateGroup.alpha = 0f;
            stateGroup.blocksRaycasts = false;
            stateGroup.interactable = false;
            hideStateChip = HideStateChip;
            Image icon = UiKit.Icon(stateChip, UiKit.Ic("warning", Theme.IconSmall), Theme.IconSmall, Theme.Danger);
            UiKit.TopLeft(icon.rectTransform, Theme.S8, (StateChipHeight - Theme.IconSmall) * 0.5f, Theme.IconSmall, Theme.IconSmall);
            stateText = UiKit.Lift(UiKit.Bold(stateChip, "", Theme.F13, Theme.Bone, TextAnchor.MiddleLeft));
            stateText.horizontalOverflow = HorizontalWrapMode.Overflow;
            stateChip.gameObject.SetActive(false);
        }

        /// <summary>Where the chip rests: over the bars, or right of the rescue button and level with its middle.</summary>
        private Vector2 StateChipRest()
        {
            if (lastRescue == 1)
            { return new Vector2(Theme.Edge + rescueWidth + Theme.S8, Theme.Edge + CapsuleHeight + Theme.S8 + (ChipHeight - StateChipHeight) * 0.5f); }
            return new Vector2(Theme.Edge + BarsX, Theme.Edge + CapsuleHeight + StateChipGap);
        }

        /// <summary>0 nothing wrong (the chip fades and sinks 4 px), else the reason: 1 pack too small, 2 no path, 3 trapped.</summary>
        private void ShowStateChip(int trouble)
        {
            Vector2 rest = StateChipRest();
            if (trouble == 0)
            {
                // It sinks where it is: it does not slide over the rescue button that leaves with it.
                if (stateChip.gameObject.activeSelf)
                {
                    UiMotion.Alpha(stateGroup, 0f, StateChipTime, Ease.OutCubic, 0f, hideStateChip);
                    UiMotion.Pos(stateChip, stateChip.anchoredPosition - new Vector2(0f, StateChipRise), StateChipTime, Ease.OutCubic);
                }
                return;
            }
            stateText.text = loc.T(trouble == 1 ? "hud.state_small_pack" : (trouble == 2 ? "hud.state_no_path" : "hud.state_trapped"));
            float textWidth = TextWidth(stateText);
            float x = Theme.S8 + Theme.IconSmall + 4f;
            UiKit.TopLeft(stateText.rectTransform, x, 0f, textWidth, StateChipHeight);
            stateChip.sizeDelta = new Vector2(x + textWidth + Theme.S8, StateChipHeight);
            if (!stateChip.gameObject.activeSelf)
            {
                stateChip.gameObject.SetActive(true);
                stateGroup.alpha = 0f;
                stateChip.anchoredPosition = rest - new Vector2(0f, StateChipRise);
            }
            UiMotion.Alpha(stateGroup, 1f, StateChipTime, Ease.OutCubic);
            UiMotion.Pos(stateChip, rest, StateChipTime, Ease.OutCubic);
        }

        private void HideStateChip()
        {
            if (stateTrouble == 0)
            {
                stateChip.gameObject.SetActive(false);
            }
        }

        private UiKit.UiButton CapsuleIcon(string icon, float x, UnityEngine.Events.UnityAction onClick)
        {
            UiKit.UiButton b = UiKit.IconButton(capsule, UiKit.Ic(icon), CapsuleButton, Theme.IconInline, ButtonKind.Ghost, onClick);
            UiKit.TopLeft(b.Rt, x, CapsuleInset, CapsuleButton, CapsuleButton);
            return b;
        }

        // ------------------------------------------------------------------ details

        private void BuildDetailPopover()
        {
            detailPop = new UiPopover(popLayer, false);
            RectTransform p = detailPop.Panel;
            Text title = UiKit.Lift(UiKit.Bold(p, loc.T("hud.my_miner"), Theme.F18, Theme.Bone, TextAnchor.MiddleLeft));
            UiKit.TopLeft(title.rectTransform, PopoverPad, Theme.S12, DetailWidth - 2f * PopoverPad, 24f);
            float y = Theme.S12 + 24f + Theme.S8;
            // Every row the same way: what it is in Mid on the left, its value in bold Bone on the right edge.
            detailToolName = DetailLine(p, y, "pickaxe", "", out detailToolSpec);
            y += DetailRow;
            // "현재 깊이" is my depth: the one "me" diamond of the world, the map and the depth chip (H1), not the old glyph.
            DetailLine(p, y, "depth", loc.T("detail.depth_now"), out detailDepth);
            Image depthGlyph = UiKit.Icon(p, MeMark.Ui, MeMark.Size, Color.white);
            UiKit.TopLeft(depthGlyph.rectTransform, PopoverPad + (Theme.IconInline - MeMark.Size) * 0.5f, y + (DetailRow - MeMark.Size) * 0.5f, MeMark.Size, MeMark.Size);
            y += DetailRow;
            DetailLine(p, y, "goal", loc.T("detail.depth_max"), out detailReached);
            y += DetailRow + Theme.S8;
            Image line = UiKit.Flat("Divider", p, Theme.Hairline);
            line.raycastTarget = false;
            UiKit.TopLeft(line.rectTransform, PopoverPad, y, DetailWidth - 2f * PopoverPad, 1f);
            y += 1f + Theme.S4;
            // Auto sell: a switch once it is bought, a locked row with its price until then.
            autoSellButton = UiKit.Button(p, UiKit.Ic("auto_sell"), loc.T("tip.auto_sell"), Theme.F15, ButtonKind.Ghost, () =>
            {
                w.Player.AutoReturnEnabled = !w.Player.AutoReturnEnabled;
                MineAudio.Cue("toggle");
                slowTimer = 0f;
            });
            HorizontalLayoutGroup row = autoSellButton.Rt.GetComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleLeft;
            row.padding = new RectOffset(8, 8, 0, 0);
            UiKit.TopLeft(autoSellButton.Rt, PopoverPad - 8f, y, DetailWidth - 2f * PopoverPad + 16f, Theme.ControlH);
            autoSellTip = autoSellButton.Tip(loc.T("tip.auto_sell"), null, loc.T("tip.auto_sell_desc")).At(TipSide.Above);
            openAutoSellUpgrade = OpenAutoSellUpgrade;
            autoSellButton.LockedClick = openAutoSellUpgrade;
            // The same switch as everywhere; here the whole row is its button.
            autoSwitch = UiKit.MakeToggleView(autoSellButton.Rt);
            autoSwitch.Rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.Place(autoSwitch.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(36f, 20f));
            autoSellPrice = UiKit.Lift(UiKit.Bold(autoSellButton.Rt, "", Theme.F15, Theme.Amber, TextAnchor.MiddleRight));
            autoSellPrice.horizontalOverflow = HorizontalWrapMode.Overflow;
            autoSellPrice.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.Place(autoSellPrice.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(120f, 20f));
            autoSellPrice.gameObject.SetActive(false);
            p.sizeDelta = new Vector2(DetailWidth, y + Theme.ControlH + Theme.S8);
        }

        /// <summary>One detail row: icon 20 ("depth": the caller places the diamond), label on the left, value on the right. Returns the label, hands out the value.</summary>
        private Text DetailLine(RectTransform p, float y, string icon, string label, out Text value)
        {
            if (icon != "depth")
            {
                Image glyph = UiKit.Icon(p, UiKit.Ic(icon), Theme.IconInline, Theme.Mid);
                UiKit.TopLeft(glyph.rectTransform, PopoverPad, y + (DetailRow - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
            }
            Text name = UiKit.Lift(UiKit.Line(p, label, Theme.F15, Theme.Mid, TextAnchor.MiddleLeft));
            UiKit.TopLeft(name.rectTransform, PopoverPad + Theme.IconInline + Theme.S8, y, 160f, DetailRow);
            value = UiKit.Lift(UiKit.Bold(p, "", Theme.F15, Theme.Bone, TextAnchor.MiddleRight));
            value.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(value.rectTransform, DetailWidth - PopoverPad - 220f, y, 220f, DetailRow);
            return name;
        }

        /// <summary>The details open 8 px above the capsule, or above the rescue button or the state chip when one is up.</summary>
        private float DetailGap()
        {
            if (lastRescue == 1)
            { return Theme.S8 + ChipHeight + Theme.S8; }
            return Theme.S8 + (stateTrouble > 0 ? StateChipHeight + StateChipGap : 0f);
        }

        /// <summary>Opens or closes the details above the capsule (tool, depths, auto sell).</summary>
        public void TogglePlayerDetail()
        {
            if (detailPop.IsOpen)
            {
                detailPop.Close();
            }
            else
            {
                lastAutoState = -2;
                UpdateDetail();
                detailPop.Show(capsule, TipSide.Above, DetailGap());
            }
            ShowDetailState();
            slowTimer = 0f;
        }

        /// <summary>The chevron is lit and points the other way while the details are up.</summary>
        private void ShowDetailState()
        {
            bool open = detailPop.IsOpen;
            detailButton.SetSelected(open);
            detailButton.Icon.rectTransform.localScale = new Vector3(1f, open ? -1f : 1f, 1f);
        }

        private void OpenRecallUpgrade()
        {
            Panels.FocusUpgrade("Player", "player.recall");
        }

        private void OpenAutoSellUpgrade()
        {
            Panels.FocusUpgrade("Player", "player.autoReturn");
        }

        /// <summary>The instant return was asked for (G) before it is bought: the button says no and shows what it costs.</summary>
        public void FlashRecallLocked()
        {
            recallButton.Shake();
            UiTooltip.Flash(recallTip, 2f);
        }

        // ------------------------------------------------------------------ update

        /// <summary>Ten times a second. Bars move by anchors; a text is written only when what it says changed.</summary>
        private void UpdateCapsule()
        {
            PlayerAgent p = w.Player;
            staminaBar.Set(p.StaminaFraction);
            float fill = p.Backpack.Fill01;
            cargoBar.Set(fill);
            int energy = Mathf.CeilToInt(p.StaminaFraction * 100f);
            int load = Mathf.FloorToInt(fill * 100f);
            if (energy != energyShown)
            {
                energyShown = energy;
                energyValue.text = energy + "%";
            }
            if (load != loadShown)
            {
                loadShown = load;
                loadValue.text = load + "%";
            }
            int full = fill >= PackAlmostFull ? 1 : 0;
            if (full != lastPackFull)
            {
                if (full == 1 && lastPackFull == 0)
                {
                    CanvasRenderer bar = cargoBar.FillImage.canvasRenderer;
                    // One flash, not a state: bright at once and back to amber within a third of a second.
                    UiMotion.Tint(bar, CargoFlash, 0f);
                    UiMotion.Tint(bar, Theme.Amber, 0.32f, Ease.OutCubic);
                }
                lastPackFull = full;
            }
            UpdateSell(p, full == 1);
            if (fill < 0.99f)
            {
                packFullFloatShown = false;
            }
            bool tooSmall = TooSmallPack(p);
            bool noPath = NoPath(p);
            // Only what is wrong shows on the screen (E1); what my miner is doing is in the portrait's tooltip. The new
            // trouble is known before the rescue button moves the chip beside it (or lets it sink where it is).
            int trouble = tooSmall ? 1 : (noPath ? 2 : (p.Motor.Isolated ? 3 : 0));
            bool troubleChanged = trouble != stateTrouble;
            stateTrouble = trouble;
            int rescue = p.Motor.Isolated || noPath ? 1 : 0;
            if (rescue != lastRescue)
            {
                lastRescue = rescue;
                ShowRescue(rescue == 1);
            }
            if (troubleChanged)
            {
                ShowStateChip(trouble);
                if (detailPop.IsOpen)
                {
                    detailPop.Show(capsule, TipSide.Above, DetailGap());
                }
            }
            if (lastRecallState < 0)
            {
                // The 6 px Amber dot: it can be paid now.
                int afford = w.Upgrades.CanBuy(w.Defs.GetUpgrade("player.recall")) ? 1 : 0;
                if (afford != recallAffordShown)
                {
                    recallAffordShown = afford;
                    recallDot.gameObject.SetActive(afford == 1);
                }
            }
            if (detailPop.IsOpen)
            {
                UpdateDetail();
            }
        }

        /// <summary>
        /// The sell button: nothing to sell (dim glyph and "$0" in Low: it always shows its value, E5), something to sell
        /// (glyph and what it will bring, in Amber), or a pack that asks to be sold (the amber main action). The estimate is
        /// worked out when the pack's weight changed.
        /// </summary>
        private void UpdateSell(PlayerAgent p, bool full)
        {
            long grams = p.Backpack.MassGrams;
            int state = grams <= 0 ? 0 : (full ? 2 : 1);
            bool layout = false;
            if (grams != sellGrams)
            {
                sellGrams = grams;
                if (grams <= 0 && sellQuote != SellNothing)
                {
                    sellQuote = SellNothing;
                    sellButton.SetText(SellNothing);
                    layout = true;
                }
                if (grams > 0)
                {
                    string quote = UiFmt.MoneyRough(w.Sales.Quote(p.Backpack, w.SellMultiplierPermille));
                    if (quote != sellQuote)
                    {
                        sellQuote = quote;
                        sellButton.SetText(quote);
                        layout = true;
                    }
                }
            }
            if (state != lastSellState)
            {
                bool turning = state == 2 && lastSellState >= 0;
                lastSellState = state;
                layout = true;
                sellButton.SetInteractable(state != 0);
                sellButton.SetKind(state == 2 ? ButtonKind.Primary : ButtonKind.Ghost);
                // The price is bold in every state (SetKind sets the weight by kind).
                sellButton.Label.fontStyle = FontStyle.Bold;
                if (state == 1)
                {
                    sellButton.SetFg(Theme.Amber, Theme.Amber);
                }
                else
                {
                    sellButton.ClearFg();
                }
                if (turning)
                {
                    TurnSellAmber();
                }
                tipQuoteGrams = -1;
            }
            if (!layout)
            { return; }
            float width = Mathf.Clamp(8f + Theme.IconInline + 6f + TextWidth(sellButton.Label) + 10f, CapsuleButton, SellMaxWidth);
            if (width == sellWidth)
            { return; }
            sellWidth = width;
            UiKit.TopLeft(sellButton.Rt, SellRight - width, CapsuleInset, width, CapsuleButton);
        }

        /// <summary>
        /// H7: the look of the main action is in place (set at once by ClearFg); it is played in from the quiet one. The fill
        /// comes up from nothing, the words and the glyph turn from Amber to their dark ink, all over 160 ms, while the
        /// button swells 0.92 -> 1.04 -> 1 about its middle. Clicks are taken throughout (the raycast keeps its rest size).
        /// </summary>
        private void TurnSellAmber()
        {
            CanvasRenderer bg = sellButton.Bg.canvasRenderer;
            Color fill = bg.GetColor();
            bg.SetColor(Theme.Alpha(fill, 0f));
            UiMotion.Tint(bg, fill, SellTurn, Ease.OutCubic);
            CanvasRenderer word = sellButton.Label.canvasRenderer;
            Color ink = word.GetColor();
            word.SetColor(Theme.Amber);
            UiMotion.Tint(word, ink, SellTurn, Ease.OutCubic);
            if (sellButton.Icon != null)
            {
                CanvasRenderer glyph = sellButton.Icon.canvasRenderer;
                Color glyphInk = glyph.GetColor();
                glyph.SetColor(Theme.Amber);
                UiMotion.Tint(glyph, glyphInk, SellTurn, Ease.OutCubic);
            }
            UiMotion.SnapScaleCentred(sellButton.Rt, sellButton.Nudge, SellTurnFrom);
            UiMotion.ScaleCentred(sellButton.Rt, sellButton.Nudge, 1f, SellTurn, Ease.Swell);
        }

        /// <summary>
        /// The rescue button comes with a fade and an 8 px rise; it leaves shrinking to 0.92 and fading on its one group,
        /// slow at first, in 90 ms (E12: a fast start left a dim red shell). It takes clicks only while it is wanted. The
        /// state chip moves beside it while it is up.
        /// </summary>
        private void ShowRescue(bool on)
        {
            rescueGroup.blocksRaycasts = on;
            Vector2 rest = new Vector2(Theme.Edge, Theme.Edge + CapsuleHeight + Theme.S8);
            if (on)
            {
                if (!rescueRoot.gameObject.activeSelf)
                {
                    rescueRoot.gameObject.SetActive(true);
                    rescueGroup.alpha = 0f;
                    rescueRoot.anchoredPosition = rest - new Vector2(0f, 8f);
                }
                UiMotion.SnapScaleCentred(rescueRoot, rescueNudge, 1f);
                UiMotion.Alpha(rescueGroup, 1f, RescueIn, Ease.OutCubic);
                UiMotion.Pos(rescueRoot, rest, RescueIn, Ease.OutCubic);
            }
            else if (rescueRoot.gameObject.activeSelf)
            {
                UiMotion.Alpha(rescueGroup, 0f, RescueOut, Ease.InCubic, 0f, hideRescue);
                UiMotion.ScaleCentred(rescueRoot, rescueNudge, RescueOutScale, RescueOut, Ease.InCubic);
            }
            if (stateTrouble > 0)
            {
                UiMotion.Pos(stateChip, StateChipRest(), StateChipTime, Ease.OutCubic);
            }
            if (detailPop.IsOpen)
            {
                // The details step up or down so that the button and the panel never cover each other.
                detailPop.Show(capsule, TipSide.Above, DetailGap());
            }
        }

        /// <summary>The lines of the details panel: put together when the tool, its numbers or a depth (to 10 cm) changed.</summary>
        private void UpdateDetail()
        {
            PlayerAgent p = w.Player;
            ToolDef tool = w.Defs.GetTool(p.ToolId);
            if (!ReferenceEquals(tool, lastDetailTool) || p.RangeLevel != lastDetailRange || p.Power != lastDetailPower || p.MineRate != lastDetailRate)
            {
                lastDetailTool = tool;
                lastDetailRange = p.RangeLevel;
                lastDetailPower = p.Power;
                lastDetailRate = p.MineRate;
                int size = MiningTargeting.ToolSize(tool, p.RangeLevel);
                MiningShapeType shape = tool != null ? MiningTargeting.ShapeOf(tool) : MiningShapeType.Square;
                string sizeText = shape == MiningShapeType.Square ? size + "×" + size + " cm" : (shape == MiningShapeType.Circle ? "r " + size + " cm" : size + " cm");
                detailToolName.text = loc.T("tool.short." + (tool != null ? tool.id : "pickaxe"));
                detailToolSpec.text = loc.F("detail.tool_spec", sizeText, p.Power, p.MineRate.ToString("0.##", CultureInfo.InvariantCulture));
            }
            long depth = (long)Math.Round(p.DepthMeters * 10.0);
            long reached = (long)Math.Round(w.MaxReachedDepthMeters * 10.0);
            if (depth != lastDetailDepth || reached != lastDetailReached)
            {
                lastDetailDepth = depth;
                lastDetailReached = reached;
                detailDepth.text = UiFmt.Length(depth / 10.0);
                detailReached.text = UiFmt.Length(reached / 10.0);
            }
            int autoState = !p.AutoReturnUnlocked ? -1 : (p.AutoReturnEnabled ? 1 : 0);
            if (autoState == lastAutoState)
            { return; }
            bool first = lastAutoState == -2;
            lastAutoState = autoState;
            bool locked = autoState < 0;
            autoSellButton.SetLocked(locked);
            autoSwitch.Rt.gameObject.SetActive(!locked);
            autoSellPrice.gameObject.SetActive(locked);
            if (locked)
            {
                string price = UiFmt.Money(w.Upgrades.NextCost(w.Defs.GetUpgrade("player.autoReturn")));
                autoSellPrice.text = price;
                autoSellTip.SetLockedPrice(price, loc.T("tip.recall_where"));
                return;
            }
            autoSellTip.SetLocked(null);
            // The knob slides; the state was switched by the click itself.
            autoSwitch.Set(autoState == 1, first);
        }

        /// <summary>The pack cannot hold even the lightest ore: nothing can be dug.</summary>
        private bool TooSmallPack(PlayerAgent p)
        {
            return p.Backpack.CapacityGrams < w.Defs.Materials.LightestMassGrams;
        }

        /// <summary>The last order failed for want of a path, a moment ago, below the surface.</summary>
        private bool NoPath(PlayerAgent p)
        {
            return p.LastFailKey == "fail.unreachable" && w.Clock.SimTime - p.LastFailTime < 20.0 && !p.OnSurface;
        }

        /// <summary>
        /// The portrait's tooltip says what my miner is doing (E1: the line left the capsule): its title and key, and that
        /// state as its line, put together only when the state changed (asked four times a second while it is up).
        /// </summary>
        private void FillPortraitTip()
        {
            PlayerAgent p = w.Player;
            bool tooSmall = TooSmallPack(p);
            bool noPath = NoPath(p);
            long key = StatusKey(p, tooSmall, noPath);
            if (key == portraitTipKey)
            { return; }
            portraitTipKey = key;
            string state = StatusText(p, tooSmall, noPath);
            portraitTip.Desc = state.Length > 0 ? state : null;
        }

        /// <summary>
        /// Everything the state line of my miner reports, as one number: the line is put together again only when this
        /// changes.
        /// </summary>
        private static long StatusKey(PlayerAgent p, bool tooSmall, bool noPath)
        {
            if (tooSmall)
            { return -1L; }
            if (noPath)
            { return -2L; }
            long what = 0L;
            if (p.Job != null)
            {
                what = 1000L + Mathf.RoundToInt(p.Job.Progress * 100f);
            }
            else if (p.Current != null)
            {
                what = 1L + (int)p.Current.Phase * 16 + (int)p.Current.Type;
            }
            return (what << 32) + p.Queue.Count;
        }

        /// <summary>"판매하러 이동 중 · 예약 3", or nothing at all while my miner just stands there.</summary>
        private string StatusText(PlayerAgent p, bool tooSmall, bool noPath)
        {
            if (tooSmall)
            { return loc.T("hud.state_small_pack"); }
            if (noPath)
            { return loc.T("hud.state_no_path"); }
            string status = null;
            if (p.Job != null)
            {
                status = loc.F("cmd.big_job", Mathf.RoundToInt(p.Job.Progress * 100f));
            }
            else if (p.Current != null)
            {
                status = CommandStatus(p.Current);
            }
            if (p.Queue.Count > 0)
            {
                string queued = loc.F("hud.state_queue", p.Queue.Count);
                status = status == null ? queued : status + " · " + queued;
            }
            return status ?? "";
        }

        private string CommandStatus(PlayerCommand c)
        {
            switch (c.Phase)
            {
                case CommandPhase.Pathing:
                    return loc.T("cmd.pathing");
                case CommandPhase.Moving:
                    return loc.T(c.Type == PlayerCommandType.Mine || c.Type == PlayerCommandType.Dig ? "cmd.approach" : (c.Type == PlayerCommandType.Sell ? "cmd.to_camp" : "cmd.moving"));
                case CommandPhase.WaitingStamina:
                    return loc.T("cmd.wait_stamina");
                case CommandPhase.Acting:
                    return loc.T(c.Type == PlayerCommandType.Dig ? "cmd.digging" : (c.Type == PlayerCommandType.Mine ? "cmd.mining" : "cmd.selling"));
                default:
                    return null;
            }
        }

        private void FillBarsTip()
        {
            PlayerAgent p = w.Player;
            int stamina = Mathf.FloorToInt(p.Stamina);
            int maxStamina = Mathf.RoundToInt(p.MaxStamina);
            long grams = p.Backpack.MassGrams;
            long capacity = p.Backpack.CapacityGrams;
            if (stamina == tipStamina && maxStamina == tipMaxStamina && grams == tipBagGrams && capacity == tipBagCapacity)
            { return; }
            tipStamina = stamina;
            tipMaxStamina = maxStamina;
            tipBagGrams = grams;
            tipBagCapacity = capacity;
            string text = loc.F("tip.bars_stamina", stamina, maxStamina) + " · " + loc.F("tip.bars_pack", PackAmount(grams, capacity), UiFmt.Mass(capacity));
            if (grams > 0)
            {
                text += " · " + loc.F("tip.sell_quote", UiFmt.Money(w.Sales.Quote(p.Backpack, w.SellMultiplierPermille)));
            }
            barsTip.Desc = text;
        }

        /// <summary>"2.3" of "배낭 2.3 / 5 kg": the unit once when both weights are in it (H8), "150 g" otherwise.</summary>
        private static string PackAmount(long grams, long capacity)
        {
            string s = UiFmt.Mass(grams);
            if (grams < 1000 || capacity < 1000 || capacity >= 1000000 || grams >= 1000000)
            { return s; }
            return s.Substring(0, s.Length - 3);
        }

        private void FillSellTip()
        {
            PlayerAgent p = w.Player;
            long grams = p.Backpack.MassGrams;
            if (grams == tipQuoteGrams)
            { return; }
            tipQuoteGrams = grams;
            if (grams > 0)
            {
                sellTip.SetStatus(UiKit.Ic("coin"), loc.F("tip.sell_quote", UiFmt.Money(w.Sales.Quote(p.Backpack, w.SellMultiplierPermille))), Theme.Amber);
            }
            else
            {
                sellTip.SetStatus(null, loc.T("tip.sell_empty"), Theme.Mid);
            }
        }
    }
}
