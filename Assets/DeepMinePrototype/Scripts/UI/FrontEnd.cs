using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Everything around the game itself: the main screen (drawn over the paused mine, so there is no second scene to
    /// load), the yes/no question before a restart, the first-run tutorial's progress chip (its steps are shown in the
    /// world by HudController.Cues) and, in FrontEnd.System.cs, the left system panel of Esc.
    /// </summary>
    public sealed partial class FrontEnd
    {
        /// <summary>The five facts of a mine the tutorial reads (StepDone): dug, sold, upgraded, hiring unlocked, hired.</summary>
        public const int TutorialSteps = 5;
        private const float MenuWidth = 520f;
        /// <summary>The left system panel's width in canvas units: what it covers of the world (PanelOcclusion).</summary>
        public const float SystemWidth = MenuWidth;
        private const float MenuInset = 72f;
        private const float MenuButtonWidth = 376f;
        private const float MenuButtonHeight = 48f;
        private const float MenuFade = 0.16f;

        private IGameUiHost host;
        private GameWorld w;
        private Localization loc;
        private HudController hud;
        private RectTransform layer;
        private RectTransform menuRoot;
        private CanvasGroup menuGroup;
        private UiKit.Dialog confirm;
        private Action confirmAction;

        /// <summary>The chip stepping aside for a sheet: 120 ms, fast at first (M8).</summary>
        private const float CardMove = 0.12f;
        private const float CardFade = 0.12f;
        public const float CardHeight = 32f;
        private static readonly Color DotAhead = Theme.Low;
        /// <summary>Step dots: 6 px, 6 px apart, drawn as whole pixels (an 8 px image with a 1 px clear edge).</summary>
        private const float DotSize = 6f;
        private const float DotPitch = 12f;
        private RectTransform card;
        private float cardWidth;
        private readonly Image[] dots = new Image[TutorialController.Steps];
        private CanvasGroup cardGroup;
        private Action hideCard;
        private bool cardShown;
        private Vector2 cardSpot = new Vector2(0f, -Theme.Edge);
        private float cardCover = -1f;
        private float cardChips = -1f;
        private float cardScreen = -1f;
        private int shownStep = -2;
        private float pollTimer;
        private TutorialFacts facts;
        private int placedSeen;

        /// <summary>The step machine: what is asked now, what was done. HudController.Cues draws the step in the world.</summary>
        public readonly TutorialController Tutorial = new TutorialController();
        /// <summary>Workers put somewhere by dragging them out of the list, this run (the crew list counts them here).</summary>
        public static int WorkersPlaced;

        /// <summary>A worker was dragged from the list to a place in the mine: the tutorial's last step is that.</summary>
        public static void NoteWorkerPlaced()
        {
            WorkersPlaced++;
        }

        public bool ConfirmOpen
        {
            get { return confirm != null; }
        }

        /// <summary>The tutorial card is on screen (the "paused" chip makes room for it).</summary>
        public bool CardVisible
        {
            get { return cardShown; }
        }

        /// <summary>Where the card is (or is going): its top centre from the top centre of the screen.</summary>
        public Vector2 CardSpot
        {
            get { return cardSpot; }
        }

        /// <summary>How tall the chip is.</summary>
        public float CardHeightNow
        {
            get { return CardHeight; }
        }

        public void Init(IGameUiHost h, RectTransform frontLayer, RectTransform cardLayer, HudController owner)
        {
            host = h;
            w = h.World;
            loc = w.Defs.Loc;
            hud = owner;
            layer = frontLayer;
            BuildCard(cardLayer);
            Tutorial.Resume(h.TutorialStep);
            placedSeen = WorkersPlaced;
            if (ReopenAt != SystemPage.Closed)
            {
                // A language switch rebuilt the HUD from inside the system panel: it is up again where it was, at once.
                SystemPage page = ReopenAt;
                ReopenAt = SystemPage.Closed;
                OpenSystem(page, true);
            }
        }

        // ------------------------------------------------------------------ main screen

        public void ShowMenu()
        {
            HideMenu();
            CloseSystem(true);
            menuRoot = UiKit.Rect("MainMenu", layer);
            UiKit.Stretch(menuRoot, 0, 0, 0, 0);
            // Its own canvas: the screen fades in, and its buttons re-batch nothing behind it.
            UiKit.OwnCanvas(menuRoot, true);
            menuGroup = menuRoot.gameObject.AddComponent<CanvasGroup>();
            menuGroup.alpha = 0f;
            UiMotion.Alpha(menuGroup, 1f, MenuFade, Ease.OutCubic);
            RectTransform scene = MineArt.SurfaceView(menuRoot);
            MinerPortrait.Place(scene, 0, new Vector2(.294f, 58f/270f), Vector2.zero, 2, 84);
            Image logo = MineArt.Title(menuRoot);
            UiKit.Center(logo.rectTransform, 0, 230, 880, 176);
            bool hasSave = host.HasSave;
            RectTransform block = UiKit.Rect("Switchboard", menuRoot);
            UiKit.Center(block, 0, -90, 432, 332);
            MineArt.Frame(block, Theme.Ink800, true);
            for (int i=0; i<2; i++)
            {
                MineArt.Rivet(block, 12 + i*402, 12);
                MineArt.Rivet(block, 12 + i*402, 314);
            }
            UiKit.UiButton fresh = MenuChoice(block, hasSave ? 94 : 22, "pickaxe", loc.T("front.new_game"),
                hasSave ? ButtonKind.Secondary : ButtonKind.Light, hasSave ? (UnityEngine.Events.UnityAction)AskRestart : () => host.CloseMainMenu());
            UiKit.UiButton resume = MenuChoice(block, hasSave ? 22 : 94, "play", loc.T("front.continue"),
                hasSave ? ButtonKind.Light : ButtonKind.Secondary, () => host.CloseMainMenu());
            resume.SetInteractable(hasSave);
            if (!hasSave) resume.SetIcon(UiKit.Ic("lock"));
            if (hasSave)
            {
                // What "continue" continues, on hover: deepest, money, crew.
                resume.Tip(loc.T("front.continue"), null, loc.F("front.save_info", UiFmt.Length(w.MaxMinedDepthCells * WorldConstants.CellSize), UiFmt.Money(w.Wallet.BalanceCents), w.Crew.Count)).At(TipSide.Below);
            }
            fresh.Rt.name = "NewGame";
            resume.Rt.name = "Continue";
            string[] labels = { "English", "한국어", "日本語" };
            Language[] order = { Language.English, Language.Korean, Language.Japanese };
            for (int i = 0; i < order.Length; i++)
            {
                Language pick = order[i];
                bool selected = loc.Current == pick;
                UiKit.UiButton lang = UiKit.Button(block, null, labels[i], Theme.F18, ButtonKind.Secondary, () => SwitchLanguage(pick));
                UiKit.TopLeft(lang.Rt, 24 + i * 130, 178, 124, 54);
                lang.SetSelectedColors(Theme.ControlSelected, Theme.Bone);
                lang.SetSelected(selected, true);
                if (selected)
                    lang.SetAccent(false, Theme.Amber);
            }
            UiKit.UiButton quit = UiKit.Button(block, UiKit.Ic("exit"), loc.T("front.quit"), Theme.F18, ButtonKind.Secondary, () => host.QuitGame());
            UiKit.TopLeft(quit.Rt, 24, 248, 384, 60);
            var sound = UiKit.IconButton(menuRoot, UiKit.Ic("speaker"), 60f, 32f, ButtonKind.Secondary, ToggleMenuAudio);
            UiKit.Place(sound.Rt, Vector2.one, Vector2.one, Vector2.one, new Vector2(-24, -24), new Vector2(60, 60));
            MenuAudioButton = sound.Rt;
            Text version = UiKit.Line(menuRoot, "v" + Application.version, Theme.F18, Theme.Mid, TextAnchor.LowerRight);
            UiKit.Place(version.rectTransform, Vector2.right, Vector2.right, Vector2.right, new Vector2(-24, 24), new Vector2(220, 26));
        }

        private static UiKit.UiButton MenuChoice(RectTransform parent, float y, string icon, string label, ButtonKind kind, UnityEngine.Events.UnityAction click)
        {
            UiKit.UiButton b = UiKit.Button(parent, UiKit.Ic(icon), label, Theme.F24, kind, click);
            UiKit.TopLeft(b.Rt, 24, y, 384, 64);
            LayoutElement glyph = b.Icon.GetComponent<LayoutElement>();
            glyph.preferredWidth = glyph.preferredHeight = 32;
            return b;
        }

        private static void MenuButton(RectTransform block, string icon, string label, ButtonKind kind, float y, UnityEngine.Events.UnityAction onClick)
        {
            UiKit.UiButton b = UiKit.Button(block, icon != null ? UiKit.Ic(icon) : null, label, Theme.F18, kind, onClick);
            UiKit.TopLeft(b.Rt, 0, y, MenuButtonWidth, MenuButtonHeight);
        }

        public void HideMenu()
        {
            CloseConfirm();
            if (menuRoot == null)
            { return; }
            UiMotion.Stop(menuGroup);
            UnityEngine.Object.Destroy(menuRoot.gameObject);
            menuRoot = null;
            menuAudio = MenuAudioButton = null;
        }

        private void SwitchLanguage(Language language)
        {
            if (language == loc.Current)
            { return; }
            // Rebuilds the HUD; the new one opens on the main screen again because the host still has it open.
            host.SetLanguage(language);
        }

        // ------------------------------------------------------------------ question

        /// <summary>Starting over throws the current mine away: always asked first.</summary>
        public void AskRestart()
        {
            Ask(loc.T("front.restart_title"), loc.T("front.restart_body"), loc.T("front.restart_yes"), () => host.RestartGame());
        }

        public void Ask(string title, string message, string yes, Action onYes)
        {
            CloseConfirm();
            confirmAction = onYes;
            confirm = UiKit.MakeDialog(layer, title, message);
            // The key that also cancels is a keycap in the button, not a word in its name.
            UiKit.UiButton cancel = confirm.AddButton(loc.T("tip.cancel"), ButtonKind.Secondary, CloseConfirm);
            Image cap = UiKit.Keycap(cancel.Rt, "Esc");
            UiKit.Size(cap, cap.rectTransform.sizeDelta.x, 20f);
            confirm.AddButton(yes, ButtonKind.DangerFill, () =>
            {
                Action a = confirmAction;
                CloseConfirm();
                if (a != null)
                {
                    a();
                }
            });
            confirm.Open();
        }

        public void CloseConfirm()
        {
            confirmAction = null;
            if (confirm == null)
            { return; }
            // Answered as of this call (ConfirmOpen is false at once); the box only takes a moment more to fade.
            confirm.Close();
            confirm = null;
        }


        // ------------------------------------------------------------------ tutorial

        /// <summary>
        /// Top centre: eight dots and a quiet "skip", nothing else (storyboard S6). What a step asks for is shown where it
        /// happens (HudController.Cues); this only says how far along the player is and lets them leave.
        /// </summary>
        private void BuildCard(RectTransform cardLayer)
        {
            card = UiKit.Rect("Tutorial", cardLayer);
            // Placed before the frame is made: the frame hangs its pieces from the pivot it finds.
            UiKit.Place(card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -Theme.Edge), new Vector2(DotPitch, CardHeight));
            UiKit.OwnCanvas(card, true);
            cardGroup = card.gameObject.AddComponent<CanvasGroup>();
            cardGroup.alpha = 0f;
            hideCard = HideCard;
            UiKit.Frame frame = UiKit.MakeFrame(card, 12, Theme.Ink900, true, true);
            // Its own raycast target: no click through to the mine.
            Image hit = UiKit.Flat("Hit", card, Theme.Clear);
            UiKit.Stretch(hit.rectTransform, 0, 0, 0, 0);
            Sprite dotSprite = host.Catalog.Sprite("UIComponents/Dot6.png");
            for (int i = 0; i < dots.Length; i++)
            {
                Image dot = UiKit.Pill("Dot", card, Color.white);
                dot.sprite = dotSprite != null ? dotSprite : UiKit.CircleSprite;
                dot.type = Image.Type.Simple;
                dot.raycastTarget = false;
                if (dotSprite != null)
                {
                    UiKit.TopLeft(dot.rectTransform, Theme.S12 + i * DotPitch - 1f, 12f, DotSize + 2f, DotSize + 2f);
                }
                else
                {
                    UiKit.TopLeft(dot.rectTransform, Theme.S12 + i * DotPitch, 13f, DotSize, DotSize);
                }
                dot.canvasRenderer.SetColor(DotAhead);
                dots[i] = dot;
            }
            // Quiet, but a word one can read and hit: 15 px in a 32 px high area.
            UiKit.UiButton skip = UiKit.Button(card, null, loc.T("tut.skip"), Theme.F18, ButtonKind.Ghost, () => host.EndTutorial());
            skip.SetFg(Theme.Mid, Theme.Bone);
            float skipWidth = Mathf.Ceil(skip.Label.preferredWidth) + 2f * Theme.S12;
            float dotsEnd = Theme.S12 + (dots.Length - 1) * DotPitch + DotSize;
            cardWidth = Mathf.Ceil((dotsEnd + Theme.S8 + skipWidth) * 0.5f) * 2f;
            UiKit.Place(skip.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(skipWidth, CardHeight));
            frame.SetSize(new Vector2(cardWidth, CardHeight), 0f);
            card.gameObject.SetActive(false);
        }

        /// <summary>
        /// A fact of the mine, not a window that was opened: ore was dug (0), a sale was paid (1), an upgrade was bought (2),
        /// hiring was unlocked (3), a worker was hired (4). A player who did one before being asked is never asked.
        /// </summary>
        public static bool StepDone(GameWorld w, int step)
        {
            switch (step)
            {
                case 0:
                    return w.Player.LifetimeCellsMined > 0;
                case 1:
                    return w.Sales.SalesCount > 0;
                case 2:
                    for (int i = 0; i < w.Defs.Upgrades.Length; i++)
                    {
                        if (w.Upgrades.Level(w.Defs.Upgrades[i].id) > 0)
                        { return true; }
                    }
                    return false;
                case 3:
                    return w.Upgrades.Level("crew.recruit") > 0;
                default:
                    return w.Crew.Count > 0;
            }
        }

        public static TutorialFacts ReadFacts(GameWorld w)
        {
            TutorialFacts f = new TutorialFacts();
            f.Dug = StepDone(w, 0);
            f.Sold = StepDone(w, 1);
            f.Upgraded = StepDone(w, 2);
            f.HireUnlocked = StepDone(w, 3);
            f.Hired = StepDone(w, 4);
            return f;
        }

        private void HideCard()
        {
            if (!cardShown && card != null)
            {
                card.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Top centre; while a sheet is open, centred in the free part of the top edge between the chip row and the
        /// sheet; under the chip row when there is no room beside the chips. Worked out again only when the sheet, the
        /// chips or the screen changed.
        /// </summary>
        private void PlaceCard()
        {
            if (!cardShown)
            { return; }
            float cover = hud.Panels.CoveredFromRight;
            float chips = hud.ChipsRight;
            float screen = hud.LogicalSize.x;
            if (cover == cardCover && chips == cardChips && screen == cardScreen)
            { return; }
            bool first = cardCover < 0f;
            cardCover = cover;
            cardChips = chips;
            cardScreen = screen;
            float x = 0f;
            bool low = false;
            if (cover > 0f)
            {
                float left = chips + Theme.S12;
                float right = screen - cover - Theme.S12;
                low = right - left < cardWidth;
                x = Mathf.Round(((low ? Theme.Edge : left) + right) * 0.5f - screen * 0.5f);
            }
            Vector2 spot = new Vector2(x, low ? -(Theme.Edge + 40f + Theme.S8) : -Theme.Edge);
            if (w.StageRules) spot.y = -(Theme.Edge + StripHeight + Theme.S8);
            if (spot == cardSpot && !first)
            { return; }
            cardSpot = spot;
            UiMotion.Pos(card, spot, first ? 0f : DeviceSettings.Motion(CardMove), Ease.OutCubic);
        }

        /// <summary>A sheet opened, closed or changed size: the chip steps aside on that same frame.</summary>
        public void SheetChanged()
        {
            PlaceCard();
        }

        public void Tick(float dt)
        {
            TickStageScreens(dt);
            int step = host.TutorialStep;
            if (step != Tutorial.Step)
            {
                // Started, skipped or set from outside (replay, a loaded game): the machine follows the host.
                Tutorial.Resume(step);
                placedSeen = WorkersPlaced;
                pollTimer = 0f;
            }
            if (step >= 0 && !host.MenuOpen)
            {
                if (WorkersPlaced != placedSeen)
                {
                    placedSeen = WorkersPlaced;
                    Tutorial.NoteDeployed();
                }
                Tutorial.TickOffer(dt);
                // Facts of the mine are read five times a second; the player's own actions count on the frame they happen.
                pollTimer -= dt;
                if (pollTimer <= 0f)
                {
                    pollTimer = 0.2f;
                    facts = ReadFacts(w);
                }
                if (Tutorial.Advance(facts))
                {
                    step = Tutorial.Step;
                    host.TutorialStep = step;
                    if (step < 0)
                    {
                        hud.ShowToast(loc.T("tut.done"), Theme.Positive);
                    }
                }
            }
            if (step != shownStep)
            {
                bool first = shownStep < 0;
                shownStep = step;
                for (int i = 0; step >= 0 && i < dots.Length; i++)
                {
                    UiMotion.Tint(dots[i].canvasRenderer, i < step ? Theme.Positive : (i == step ? Theme.Bone : DotAhead), first ? 0f : CardFade);
                }
            }
            bool show = step >= 0 && !host.MenuOpen && !SystemOpen && hud.ChromeVisible && hubRoot == null;
            if (show != cardShown)
            {
                // Clicks follow at once; the chip fades (120 ms) and is put away when the fade is over.
                cardShown = show;
                cardGroup.blocksRaycasts = show;
                if (show)
                {
                    card.gameObject.SetActive(true);
                    cardCover = -1f;
                }
                UiMotion.Alpha(cardGroup, show ? 1f : 0f, CardFade, show ? Ease.OutCubic : Ease.InCubic, 0f, show ? null : hideCard);
            }
            if (show)
            {
                PlaceCard();
            }
        }
    }
}
