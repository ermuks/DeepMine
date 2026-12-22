using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// My miner, bottom-left: portrait (click = find me; its tooltip says what my miner is doing), charge and cargo as
    /// two bars, and three buttons: walk and sell (it carries what the pack is worth), instant return (always there, a
    /// labelled chip until it is bought), details. The bars show both current values and limits; tool and depths in the details
    /// panel above. Only something wrong (blocked, trapped, a pack too small) is said on the screen, in a small chip
    /// above the capsule.
    /// </summary>
    public sealed partial class HudController
    {
        private const float CapsuleHeight = 64f;
        private const float CapsuleButton = ActionHeight;
        private const float CapsuleInset = (CapsuleHeight - CapsuleButton) * 0.5f;
        private const float PortraitSize = CapsuleButton;
        private const float BarsX = CapsuleInset + PortraitSize + Theme.S12;
        private float BarWidth => w.StageRules ? 296f : 320f;
        // A changing quote must never move the hit area under a stationary pointer.
        private float SellWidth => w.StageRules ? 136f : 112f;
        private float SellX => BarsX + BarWidth + Theme.S12;
        private float RecallX => SellX + SellWidth + Theme.S8;
        // The glyph stays centered when the purchase chip collapses into a square.
        private const float RecallGlyphX = (CapsuleButton - Theme.IconInline) * .5f;
        private const float DetailRow = 28f;
        /// <summary>The details panel keeps one width whatever the capsule's.</summary>
        private const float DetailWidth = 420f;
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
        /// <summary>Pulse the sell button when the pack reaches the warning threshold.</summary>
        private const float SellTurn = 0.16f;
        private const float SellTurnFrom = 0.92f;
        /// <summary>The return just bought, the first time only: it swells to 1.12 and back in 300 ms, a Positive ring fades in 400 ms (M15).</summary>
        private const float RecallPopTime = 0.3f;
        private const float RecallPopScale = 0.12f;
        private const float RecallRingTime = 0.4f;
        // G on the bought return plays the button's own press (critique round 3, C8): 0.92 in 60 ms, back with the usual
        // release, and a warm flash of its fill fading in 120 ms.
        private const float RecallEchoDown = 0.06f;
        private const float RecallEchoScale = 0.92f;
        private const float RecallEchoFlash = 0.12f;

        private float capsuleWidth = 420f;
        private float recallChipWidth;
        private RectTransform capsule;
        private Canvas capsuleCanvas;
        private UiKit.Frame capsuleFrame;
        private UiKit.UiButton portraitButton;
        private UiTip portraitTip;
        private UiKit.Bar staminaBar;
        private UiKit.Bar cargoBar;
        private Image actionGlyph, packGlyph;
        private Text energyValue, energyLimit, loadValue, loadLimit;
        private float energyShown = -1f, energyMaxShown = -1f;
        private long loadShown = -1, loadMaxShown = -1;
        private float gaugeWidth;
        private UiTip barsTip;
        private UiKit.UiButton sellButton;
        private UiKit.UiButton giveButton;
        private Image cartMark, packExtension;
        private bool gaugeCart, cartTipVisible, tipExtended;
        private UiTip giveTip;
        private const float GiveWidth = 96f;
        private float GiveSpace => w.ContinuousMining && w.Crew.ActiveCount > 0 ? GiveWidth + Theme.S8 : 0f;
        private Text sellVerb;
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
        private decimal sellRate;
        private string sellQuote;
        private static readonly string SellNothing = UiFmt.Money(0);
        private long portraitTipKey = long.MinValue;
        private float tipStamina = -1f;
        private float tipMaxStamina = -1f;
        private long tipBagGrams = -1;
        private long tipBagCapacity = -1;
        private long tipQuoteGrams = -1;
        private decimal tipBarsRate, tipQuoteRate;
        private long tipBarsTick = -1, tipQuoteTick = -1;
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
            // The stage capsule has no paid recall or width transition. Keep the
            // original animated frame only for the legacy buy-and-shrink variant.
            if (w.StageRules) MineArt.ShiftPlate(capsule);
            else
            {
                capsuleFrame = UiKit.MakeFrame(capsule, 8, Theme.Ink800, Theme.Clear, false, Theme.Clear);
                MineArt.Trim(capsule);
            }
            // The return's chip: glyph, "귀환" and the price (A2); its words measured before anything is placed.
            recallWord = UiKit.Lift(UiKit.Line(capsule, loc.T("hud.recall_word"), Theme.F15, UiKit.ActionInk, TextAnchor.MiddleLeft));
            recallPrice = UiKit.Lift(UiKit.Bold(capsule, UiFmt.Money(w.Upgrades.NextCost(w.Defs.GetUpgrade("player.recall"))), Theme.F15, UiKit.ActionInk, TextAnchor.MiddleLeft));
            recallPrice.horizontalOverflow = HorizontalWrapMode.Overflow;
            recallChipWidth = RecallGlyphX + Theme.IconInline + Theme.S12 + TextWidth(recallWord) + 6f + TextWidth(recallPrice) + Theme.S12;
            // Portrait in a disc: the button that brings the view back to my miner.
            portraitButton = UiKit.Blank(capsule, ButtonKind.Secondary, () => host.CameraCtl.ReturnToPlayer());
            MineArt.ShiftButton(portraitButton);
            UiKit.TopLeft(portraitButton.Rt, CapsuleInset, CapsuleInset, PortraitSize, PortraitSize);
            MinerPortrait.Place(portraitButton.Rt, 0, new Vector2(.5f, 0), new Vector2(0, 7), 1, 33);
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
            actionGlyph = UiKit.Icon(capsule, UiKit.Ic(w.ContinuousMining ? "dynamite" : "heart"), Theme.IconSmall, Color.white);
            UiKit.TopLeft(actionGlyph.rectTransform, BarsX, 12f, Theme.IconSmall, Theme.IconSmall);
            staminaBar = UiKit.MakeBar(capsule, Theme.Positive);
            MineArt.ShiftGauge(staminaBar);
            energyValue = UiKit.Line(capsule, "", Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
            energyLimit = UiKit.Line(capsule, "", Theme.F18, Theme.Mid, TextAnchor.MiddleLeft);
            energyValue.name = w.ContinuousMining ? "AutoMiningMode" : "StaminaValue";
            energyLimit.name = w.ContinuousMining ? "AutoMiningValue" : "StaminaLimit";
            // The backpack in Mid: Amber is money (I4), and a bag in Amber beside "$" read as a money bag.
            packGlyph = UiKit.Icon(capsule, UiKit.Ic("backpack"), Theme.IconSmall, Theme.Mid);
            // White fill tinted through its renderer, so the "almost full" flash can go brighter than amber.
            cargoBar = UiKit.MakeBar(capsule, Color.white);
            MineArt.ShiftGauge(cargoBar);
            if (w.ContinuousMining)
            {
                // The cart appears at the start of the eligible half of the
                // track, never as a promise that a driver has arrived.
                var track = UiKit.BarRect(cargoBar);
                packExtension = UiKit.Flat("PackExtension", track, Theme.Positive);
                packExtension.raycastTarget = false;
                packExtension.gameObject.SetActive(false);
                cartMark = UiKit.Flat("CartPickupMark", track, Theme.Bone);
                cartMark.raycastTarget = false;
                UiKit.Place(cartMark.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f), Vector2.zero, new Vector2(2, 18));
                cartMark.gameObject.SetActive(false);
            }
            loadValue = UiKit.Line(capsule, "", Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
            loadLimit = UiKit.Line(capsule, "", Theme.F18, Theme.Mid, TextAnchor.MiddleLeft);
            loadValue.name = "PackValue";
            loadLimit.name = "PackLimit";
            UpdateGaugeValues(w.Player);
            cargoBar.FillImage.canvasRenderer.SetColor(Theme.Amber);
            // The numbers behind the bars: one tooltip over the whole block.
            Image bars = UiKit.Flat("BarsHit", capsule, Theme.Clear);
            UiKit.TopLeft(bars.rectTransform, BarsX - 4f, 4f, BarWidth + 8f, CapsuleHeight - 8f);
            barsTip = UiTip.Set(bars.gameObject, loc.T("hud.my_miner")).At(TipSide.Above).Against(TipAnchor(bars.rectTransform, 4f));
            barsTip.Provider = this;
            BuildRecall();
            detailButton = CapsuleIcon("chevron_down", RecallX + recallChipWidth + Theme.S8, TogglePlayerDetail);
            MineArt.ShiftButton(detailButton);
            detailButton.SetSelectedColors(Theme.Amber, Theme.OnAmber);
            detailButton.Tip(loc.T("tip.detail"), null, loc.T(w.ContinuousMining ? "haul.detail" : "tip.detail_desc")).At(TipSide.Above).Against(TipAnchor(detailButton.Rt, CapsuleInset));
            sellButton = UiKit.Button(capsule, w.ContinuousMining ? UiKit.Ic("recall") : w.StageRules ? null : UiKit.Ic("sell"),
                "", Theme.F18, ButtonKind.Secondary, () =>
                {
                    if (w.ContinuousMining && w.Player.ReturningWithOre) w.Player.CancelAll(w);
                    else w.Player.IssueSell(w, null);
                    if (w.ContinuousMining) UpdateDelivery(w.Player);
                });
            MineArt.ShiftButton(sellButton);
            sellButton.Label.name = "PackQuote";
            HorizontalLayoutGroup sellRow = sellButton.Rt.GetComponent<HorizontalLayoutGroup>();
            sellRow.padding = new RectOffset(8, 8, 0, 0);
            sellRow.spacing = 6;
            if (w.StageRules && !w.ContinuousMining)
            {
                // A bare sum beside the load reads as inventory value. Keep the live quote
                // and name the action inside its hit area without moving the queue controls.
                sellVerb = UiKit.Bold(sellButton.Rt, loc.T("tut.verb_sell"), Theme.F18, UiKit.ActionInk, TextAnchor.MiddleCenter);
                sellVerb.raycastTarget = false;
                sellVerb.transform.SetSiblingIndex(sellButton.Label.transform.GetSiblingIndex());
                sellVerb.gameObject.AddComponent<LayoutElement>().minWidth = Mathf.Ceil(sellVerb.preferredWidth);
            }
            sellButton.Label.fontStyle = FontStyle.Bold;
            // Keep the hit area fixed while the quote grows to two decimals.
            if (sellButton.Icon != null) sellButton.Icon.GetComponent<LayoutElement>().minWidth = Theme.IconInline;
            sellButton.Label.resizeTextMinSize = 13;
            sellButton.Label.resizeTextMaxSize = Theme.F18;
            sellButton.Label.resizeTextForBestFit = true;
            UiKit.TopLeft(sellButton.Rt, SellX, CapsuleInset, SellWidth, CapsuleButton);
            sellTip = sellButton.Tip(loc.T(w.StageRules ? "tip.field_sell" : "tip.sell"), null,
                loc.T(w.StageRules ? "tip.field_sell_desc" : "tip.sell_desc")).At(TipSide.Above).Against(TipAnchor(sellButton.Rt, CapsuleInset));
            sellTip.Provider = this;
            if (w.ContinuousMining)
            {
                sellButton.Rt.name = "HaulReturn";
                giveButton = UiKit.Button(capsule, UiKit.Ic("crew"), loc.T("haul.give"), Theme.F18, ButtonKind.Secondary,
                    () =>
                    {
                        if (!w.Crew.TryPlayerHandoff()) giveButton.Shake();
                        UpdateDelivery(w.Player);
                    });
                giveButton.Rt.name = "HaulGive";
                MineArt.ShiftButton(giveButton);
                UiKit.TopLeft(giveButton.Rt, RecallX, CapsuleInset, GiveWidth, CapsuleButton);
                giveTip = giveButton.Tip(loc.T("haul.give"), null, loc.T("haul.give_desc")).At(TipSide.Above);
                giveButton.Rt.gameObject.SetActive(GiveSpace > 0);
            }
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
        /// Before purchase this control opens the upgrade row. After purchase it calls the miner home.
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
            recallButton = UiKit.IconButton(capsule, UiKit.Ic("recall"), CapsuleButton, Theme.IconInline, ButtonKind.Secondary, RecallClicked);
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
            UiKit.Place(recallRing.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(RecallX + CapsuleButton * 0.5f, -CapsuleHeight * 0.5f), Vector2.one * (CapsuleButton + 4f));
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
            CanvasRenderer face = recallButton.Bg.canvasRenderer;
            face.SetColor(new Color(1f, .92f, .75f));
            UiMotion.Tint(face, Color.white, RecallEchoFlash, Ease.OutCubic);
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
            // The look changes at once: for the move the chip's own face takes over its picture.
            recallButton.Apply();
            UiKit.TopLeft(recallButton.Rt, RecallX, CapsuleInset, width, CapsuleButton);
            UiMotion.Alpha(recallLockedGroup, locked ? 1f : 0f, bought ? RecallWordsOut : 0f, Ease.OutCubic);
            recallAffordShown = -1;
            float recallSpace = w.StageRules ? GiveSpace : width + Theme.S8;
            LayoutCapsule(RecallX + recallSpace + CapsuleButton + Theme.S8, bought ? CapsuleReflow : 0f, bought ? RecallWordsOut : 0f);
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
            var size = new Vector2(width, CapsuleHeight);
            if (capsuleFrame != null) capsuleFrame.SetSize(size, time, Ease.OutCubic, delay);
            else capsule.sizeDelta = size;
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
        /// What is wrong with my miner, only then (E1): a warning glyph and a 13 px word in a 24 px chip, 6 px above the
        /// capsule and level with the bars.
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

        /// <summary>The chip rests over the bars.</summary>
        private Vector2 StateChipRest()
        {
            return new Vector2(Theme.Edge + BarsX, Theme.Edge + CapsuleHeight + StateChipGap);
        }

        /// <summary>0 nothing wrong (the chip fades and sinks 4 px), else the reason: 1 pack too small, 2 no path, 3 trapped.</summary>
        private void ShowStateChip(int trouble)
        {
            Vector2 rest = StateChipRest();
            if (trouble == 0)
            {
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
            UiKit.UiButton b = UiKit.IconButton(capsule, UiKit.Ic(icon), CapsuleButton, Theme.IconInline, ButtonKind.Secondary, onClick);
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
            detailToolSpec.name = "ToolSpec";
            y += DetailRow;
            // "현재 깊이" is my depth: the one "me" diamond of the world, the map and the depth chip (H1), not the old glyph.
            DetailLine(p, y, "depth", loc.T("detail.depth_now"), out detailDepth);
            Image depthGlyph = UiKit.Icon(p, MeMark.Ui, MeMark.Size, Color.white);
            UiKit.TopLeft(depthGlyph.rectTransform, PopoverPad + (Theme.IconInline - MeMark.Size) * 0.5f, y + (DetailRow - MeMark.Size) * 0.5f, MeMark.Size, MeMark.Size);
            y += DetailRow;
            DetailLine(p, y, "goal", loc.T("detail.depth_max"), out detailReached);
            y += DetailRow + Theme.S8;
            // Old mines may still own the switch. Do not advertise a retired purchase.
            var auto = w.Defs.GetUpgrade("player.autoReturn");
            if (w.StageRules || (!w.Player.AutoReturnUnlocked && (auto == null || auto.retired)))
            {
                p.sizeDelta = new Vector2(DetailWidth, y + Theme.S4);
                return;
            }
            Image line = UiKit.Flat("Divider", p, Theme.Hairline);
            line.raycastTarget = false;
            UiKit.TopLeft(line.rectTransform, PopoverPad, y, DetailWidth - 2f * PopoverPad, 1f);
            y += 1f + Theme.S4;
            // Auto sell: a switch once it is bought, a locked row with its price until then.
            autoSellButton = UiKit.Button(p, UiKit.Ic("auto_sell"), loc.T("tip.auto_sell"), Theme.F15, ButtonKind.Secondary, () =>
            {
                w.Player.AutoReturnEnabled = !w.Player.AutoReturnEnabled;
                MineAudio.Cue("toggle");
                slowTimer = 0f;
            });
            HorizontalLayoutGroup row = autoSellButton.Rt.GetComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleLeft;
            row.padding = new RectOffset(8, 8, 0, 0);
            UiKit.TopLeft(autoSellButton.Rt, PopoverPad - 8f, y, DetailWidth - 2f * PopoverPad + 16f, ActionHeight);
            autoSellTip = autoSellButton.Tip(loc.T("tip.auto_sell"), null, loc.T("tip.auto_sell_desc")).At(TipSide.Above);
            openAutoSellUpgrade = OpenAutoSellUpgrade;
            autoSellButton.LockedClick = openAutoSellUpgrade;
            // The same switch as everywhere; here the whole row is its button.
            autoSwitch = UiKit.MakeToggleView(autoSellButton.Rt);
            autoSwitch.Rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.Place(autoSwitch.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(36f, 20f));
            autoSellPrice = UiKit.Lift(UiKit.Bold(autoSellButton.Rt, "", Theme.F15, UiKit.MutedInk, TextAnchor.MiddleRight));
            autoSellPrice.horizontalOverflow = HorizontalWrapMode.Overflow;
            autoSellPrice.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.Place(autoSellPrice.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(120f, 20f));
            autoSellPrice.gameObject.SetActive(false);
            p.sizeDelta = new Vector2(DetailWidth, y + ActionHeight + Theme.S8);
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

        /// <summary>Leave room above the capsule for the state chip.</summary>
        private float DetailGap()
        {
            return Theme.S8 + (stateTrouble > 0 ? StateChipHeight + StateChipGap : 0f);
        }

        /// <summary>Opens or closes the details above the capsule (tool, depths, auto sell).</summary>
        public void TogglePlayerDetail()
        {
            if (w.ContinuousMining && (w.DispatchOnly || w.Player.StageHidden)) return;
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

        private void UpdateGaugeValues(PlayerAgent p)
        {
            var bag = p.Backpack;
            // Keep the bag centred until the player actually owns the skill.
            // Continuous play never shows the old stamina row or a locked meter.
            bool continuous = w.ContinuousMining;
            bool visible = !continuous || w.AutoDynamiteUnlocked;
            bool active = continuous && w.AutoMiningTimeLeft > 0f;
            float limit = !continuous ? p.MaxStamina : !visible ? 0 :
                active ? GameWorld.AutoMiningWindowSeconds : GameWorld.AutoMiningChargeHits;
            float value = !continuous ? p.Stamina : active ? Mathf.Ceil(w.AutoMiningTimeLeft) : w.AutoMiningCharge;
            bool limitsChanged = energyMaxShown != limit || loadMaxShown != bag.CapacityGrams;
            if (limitsChanged)
            {
                energyMaxShown = limit;
                loadMaxShown = bag.CapacityGrams;
                if (continuous)
                {
                    actionGlyph.gameObject.SetActive(visible);
                    UiKit.BarRect(staminaBar).gameObject.SetActive(visible);
                    energyValue.gameObject.SetActive(visible);
                    energyLimit.gameObject.SetActive(visible);
                    energyValue.text = loc.T(active ? "stage.auto.running" : "stage.auto.charge");
                    energyValue.color = active ? Theme.Positive : Theme.Mid;
                    energyLimit.color = Theme.Bone;
                    staminaBar.FillImage.color = active ? Theme.Positive : Theme.Info;
                }
                else energyLimit.text = "/ " + UiFmt.Stamina(energyMaxShown);
                loadLimit.text = "/ " + UiFmt.PackLimit(loadMaxShown);
            }
            if (energyShown != value || limitsChanged)
            {
                energyShown = value;
                if (continuous)
                    energyLimit.text = active ? loc.F("fmt.span_s", (int)value) :
                        (int)value + " / " + GameWorld.AutoMiningChargeHits;
                else energyValue.text = UiFmt.Stamina(energyShown);
            }
            bool cart = continuous && w.Crew.HasCarts;
            if (!limitsChanged && loadShown == bag.MassGrams && gaugeCart == cart) return;
            gaugeCart = cart;
            loadShown = bag.MassGrams;
            loadValue.text = UiFmt.PackKilograms(loadShown, loadMaxShown, cart);
            if (continuous)
            {
                long previous = w.PreviousPackCapacity;
                bool extended = previous < loadMaxShown && loadShown > previous;
                packExtension.gameObject.SetActive(extended);
                if (extended)
                {
                    RectTransform segment = packExtension.rectTransform;
                    segment.anchorMin = new Vector2((float)previous / loadMaxShown, 0);
                    segment.anchorMax = new Vector2(bag.Fill01, 1);
                    segment.offsetMin = new Vector2(0, 2);
                    segment.offsetMax = new Vector2(0, -2);
                }
            }
            loadValue.color = loadShown > loadMaxShown ? Theme.Amber : Theme.Bone;

            // Align both slashes. Reserve four digits and hundredths for the current
            // load. On an unusually close last strike borrow space from both bars.
            float limitWidth = Mathf.Max(80f, Mathf.Max(TextWidth(energyLimit), TextWidth(loadLimit)));
            float valueWidth = Mathf.Max(84f, TextWidth(loadValue));
            if (continuous && visible)
                valueWidth = Mathf.Max(valueWidth, Mathf.Max(96f, TextWidth(energyValue)));
            float width = Mathf.Max(0f, BarWidth - 22f - Theme.S12 - valueWidth - Theme.S8 - limitWidth);
            if (!limitsChanged && width == gaugeWidth) return;
            gaugeWidth = width;
            float valueX = BarsX + 22f + width + Theme.S12;
            float limitX = BarsX + BarWidth - limitWidth;
            float offset = visible ? 0f : -12f;
            UiKit.TopLeft(packGlyph.rectTransform, BarsX, 36f + offset, Theme.IconSmall, Theme.IconSmall);
            UiKit.TopLeft(UiKit.BarRect(staminaBar), BarsX + 22f, 13f, width, 14f);
            UiKit.TopLeft(UiKit.BarRect(cargoBar), BarsX + 22f, 37f + offset, width, 14f);
            UiKit.TopLeft(energyValue.rectTransform, valueX, 9f, valueWidth, 22f);
            UiKit.TopLeft(loadValue.rectTransform, valueX, 33f + offset, valueWidth, 22f);
            UiKit.TopLeft(energyLimit.rectTransform, limitX, 9f, limitWidth, 22f);
            UiKit.TopLeft(loadLimit.rectTransform, limitX, 33f + offset, limitWidth, 22f);
        }

        /// <summary>Ten times a second. Bars move by anchors; a text is written only when what it says changed.</summary>
        private void UpdateCapsule()
        {
            PlayerAgent p = w.Player;
            // The office normally fades the chrome canvas as a group. The
            // player's own controls must also leave the active hierarchy
            // while the camera is following the crew without a player.
            bool present = !w.ContinuousMining || (!w.DispatchOnly && !p.StageHidden && w.StagePhase == StagePhase.Running);
            if (capsule.gameObject.activeSelf != present) capsule.gameObject.SetActive(present);
            if (!present)
            {
                if (detailPop.IsOpen) detailPop.Close();
                return;
            }
            if (w.ContinuousMining)
            {
                staminaBar.Set(w.AutoMiningTimeLeft > 0f ? w.AutoMiningTimeLeft / GameWorld.AutoMiningWindowSeconds
                    : (float)w.AutoMiningCharge / GameWorld.AutoMiningChargeHits);
            }
            else
            {
                staminaBar.Set(p.StaminaFraction);
                bool tired = p.StaminaFraction <= .1f;
                staminaBar.FillImage.color = tired ? Theme.Danger : Theme.Positive;
                energyValue.color = tired ? Theme.Danger : Theme.Bone;
            }
            float fill = p.Backpack.Fill01;
            cargoBar.Set(fill);
            UpdateGaugeValues(p);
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
            if (w.ContinuousMining) UpdateDelivery(p);
            else UpdateSell(p, full == 1);
            if (fill < 0.99f)
            {
                packFullFloatShown = false;
            }
            bool tooSmall = TooSmallPack(p);
            bool noPath = NoPath(p);
            // The portrait holds activity details. Only show warnings over the bars.
            int trouble = tooSmall ? 1 : (noPath ? 2 : (p.Motor.Isolated ? 3 : 0));
            bool troubleChanged = trouble != stateTrouble;
            stateTrouble = trouble;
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

        private void OnCargoTransferred(WorkerAgent worker, long grams)
        {
            if (!chromeVisible) return;
            string label = worker.IsCartDriver ? loc.T("haul.collected") : worker.Name(loc.IsKorean);
            foreach (var item in floats)
            {
                if (item.Owner != worker.Id || item.TransferredGrams <= 0 || item.Age > .8f) continue;
                item.TransferredGrams += grams;
                item.Text.text = label + "  +" + UiFmt.Mass(item.TransferredGrams);
                item.Half = Mathf.Ceil(item.Text.preferredWidth) * .5f;
                item.Age = 0;
                item.X = worker.Motor.X;
                item.Y = worker.Motor.Y + 1;
                return;
            }
            var receipt = SpawnFloat(worker.Motor.X, worker.Motor.Y + 1, label + "  +" + UiFmt.Mass(grams),
                Theme.Positive, 1.6f, false, worker.Id);
            if (receipt != null) receipt.TransferredGrams = grams;
        }

        private void UpdateDelivery(PlayerAgent p)
        {
            bool carts = w.Crew.HasCarts;
            if (cartMark.gameObject.activeSelf != carts) cartMark.gameObject.SetActive(carts);
            bool ready = carts && p.Backpack.Fill01 >= .5f;
            cartMark.color = ready ? Theme.Positive : Theme.Bone;
            packGlyph.sprite = ready ? MineArt.HaulCart(w.Crew.DriverRank(w.Crew.CartDriver), true) : UiKit.Ic("backpack");
            packGlyph.preserveAspect = true;
            packGlyph.color = ready ? Color.white : Theme.Mid;

            bool trip = p.ReturningWithOre;
            bool here = w.PlayerAtStageSalePoint;
            string key = trip ? (p.Backpack.IsEmpty ? "haul.back" : "haul.out") : here ? "haul.here" : "haul.sell";
            sellButton.SetText(loc.T(key));
            sellButton.SetIcon(UiKit.Ic(trip ? "close" : here ? "backpack" : "recall"));
            sellButton.SetInteractable(trip || p.CanStartDelivery(w));
            sellTip.Title = loc.T(trip ? "haul.cancel" : key);
            sellTip.Desc = loc.T(trip ? "haul.cancel_desc" : "tip.field_sell_desc");

            bool hasCrew = GiveSpace > 0;
            if (giveButton.Rt.gameObject.activeSelf != hasCrew)
            {
                giveButton.Rt.gameObject.SetActive(hasCrew);
                LayoutCapsule(RecallX + GiveSpace + CapsuleButton + Theme.S8, 0, 0);
            }
            var worker = hasCrew ? w.Crew.PlayerHandoffTarget() : null;
            bool full = p.Backpack.Fill01 >= PackAlmostFull && !trip;
            if (hasCrew)
            {
                giveButton.SetInteractable(worker != null);
                giveButton.SetKind(worker != null && full ? ButtonKind.Primary : ButtonKind.Secondary);
                giveTip.SetStatus(null, worker != null ? worker.Name(loc.IsKorean) :
                    loc.T(p.Backpack.IsEmpty ? "fail.backpack_empty" :
                        carts && w.Crew.ActiveCount == w.Crew.ActiveCarts ? "haul.cart" : "haul.near"),
                    worker == null ? Theme.Mid : Theme.Positive);
            }
            bool highlight = full && worker == null;
            sellButton.SetKind(highlight ? ButtonKind.Primary : ButtonKind.Secondary);
            if (highlight && lastSellState == 0) TurnSellAmber();
            lastSellState = full ? 1 : 0;
        }

        /// <summary>
        /// Recompute the estimate only when the load or sale multiplier changes.
        /// The button is disabled when empty and marked as the primary action near capacity.
        /// </summary>
        private void UpdateSell(PlayerAgent p, bool full)
        {
            long grams = p.Backpack.MassGrams;
            int state = grams <= 0 ? 0 : (full ? 2 : 1);
            var rate = w.SellMultiplierPermille;
            if (grams != sellGrams || rate != sellRate)
            {
                sellGrams = grams;
                sellRate = rate;
                if (grams <= 0 && sellQuote != SellNothing)
                {
                    sellQuote = SellNothing;
                    sellButton.SetText(SellNothing);
                }
                else if (grams > 0)
                {
                    string quote = UiFmt.Money(w.Sales.Quote(p.Backpack, rate));
                    if (quote != sellQuote)
                    {
                        sellQuote = quote;
                        sellButton.SetText(quote);
                    }
                }
            }
            if (state != lastSellState)
            {
                bool turning = state == 2 && lastSellState >= 0;
                lastSellState = state;
                sellButton.SetInteractable(state != 0);
                sellButton.SetKind(state == 2 ? ButtonKind.Primary : ButtonKind.Secondary);
                if (sellVerb != null) sellVerb.color = state == 0 ? UiKit.MutedInk : UiKit.ActionInk;
                // The price is bold in every state (SetKind sets the weight by kind).
                sellButton.Label.fontStyle = FontStyle.Bold;
                if (turning)
                {
                    TurnSellAmber();
                }
                tipQuoteGrams = -1;
            }
        }

        /// <summary>
        /// Keep the quote legible throughout the pulse and let the shared skin handle the colour change.
        /// </summary>
        private void TurnSellAmber()
        {
            UiMotion.SnapScaleCentred(sellButton.Rt, sellButton.Nudge, SellTurnFrom);
            UiMotion.ScaleCentred(sellButton.Rt, sellButton.Nudge, 1f, SellTurn, Ease.Swell);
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
                MiningShape strike = MiningTargeting.BuildShape(w, p, tool, 0, 0);
                int size = strike.Size;
                MiningShapeType shape = strike.Type;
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
            if (autoSellButton == null) return;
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
            return !w.StageRules && p.Backpack.CapacityGrams < w.Defs.Materials.LightestMassGrams;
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
            long grams = p.Backpack.MassGrams;
            long capacity = p.Backpack.CapacityGrams;
            var rate = w.SellMultiplierPermille;
            int next = w.ContinuousMining && w.AutoMiningTimeLeft > 0f &&
                w.DynamiteRemainingSeconds <= w.AutoMiningTimeLeft ? Mathf.CeilToInt(w.DynamiteRemainingSeconds) : -1;
            float tipValue = w.ContinuousMining ? next : p.Stamina;
            float tipLimit = w.ContinuousMining ? (w.AutoDynamiteUnlocked ? 1 : 0) : p.MaxStamina;
            bool carts = w.ContinuousMining && w.Crew.HasCarts;
            bool extended = w.ContinuousMining && packExtension.gameObject.activeSelf;
            if (tipValue == tipStamina && tipLimit == tipMaxStamina && grams == tipBagGrams && capacity == tipBagCapacity &&
                rate == tipBarsRate && tipBarsTick == w.Market.TickIndex && carts == cartTipVisible && extended == tipExtended)
            { return; }
            cartTipVisible = carts;
            tipExtended = extended;
            tipBarsTick = w.Market.TickIndex;
            tipStamina = tipValue;
            tipMaxStamina = tipLimit;
            tipBagGrams = grams;
            tipBagCapacity = capacity;
            tipBarsRate = rate;
            string text = loc.F("tip.bars_pack", UiFmt.PackKilograms(grams, capacity, carts), UiFmt.PackLimit(capacity));
            if (!w.ContinuousMining)
                text = loc.F("tip.bars_stamina", UiFmt.Stamina(p.Stamina), UiFmt.Stamina(p.MaxStamina)) + " · " + text;
            else if (w.AutoDynamiteUnlocked)
                text = (next >= 0 ? loc.F("stage.auto.next", next) :
                    loc.F("stage.auto.tip", GameWorld.AutoMiningChargeHits, GameWorld.AutoMiningWindowSeconds)) + "\n" + text;
            if (grams > 0)
            {
                var value = w.ContinuousMining ? w.Market.Estimate(p.Backpack,rate) : w.Sales.Quote(p.Backpack, rate);
                text += " · " + loc.F("tip.sell_quote", UiFmt.Money(value));
            }
            if (extended) text += "\n" + loc.F("haul.extra", UiFmt.Mass(Math.Min(grams, capacity) - w.PreviousPackCapacity));
            if (carts) text += "\n" + loc.T("haul.cart");
            barsTip.Desc = text;
        }

        private void FillSellTip()
        {
            PlayerAgent p = w.Player;
            long grams = p.Backpack.MassGrams;
            var rate = w.SellMultiplierPermille;
            if (grams == tipQuoteGrams && rate == tipQuoteRate && tipQuoteTick == w.Market.TickIndex)
            { return; }
            tipQuoteTick = w.Market.TickIndex;
            tipQuoteGrams = grams;
            tipQuoteRate = rate;
            if (grams > 0 && w.ContinuousMining)
            {
                sellTip.SetStatus(UiKit.Ic("coin"), loc.F("tip.sell_quote",
                    UiFmt.Money(w.Market.Estimate(p.Backpack,rate))), Theme.Positive);
            }
            else if (grams > 0)
            {
                sellTip.SetStatus(UiKit.Ic("coin"), loc.F("tip.sell_quote", UiFmt.Money(w.Sales.Quote(p.Backpack, rate))), Theme.Amber);
            }
            else
            {
                sellTip.SetStatus(null, loc.T("tip.sell_empty"), Theme.Mid);
            }
        }
    }
}
