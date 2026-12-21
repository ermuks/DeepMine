using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// What a step asks for, shown where it happens instead of said in a card (storyboard S6, S6b, S4b): the mouse with
    /// one word (and a dashed tile where a click digs), an arrow at the screen edge for a target out of view, a ring on
    /// the one control, the F and O key caps of the key notices. There are no walking or jump keys any more.
    /// Also here, with no words at all: why a jump did not happen (a bar where the head would hit, the lift, the missing
    /// ground), the wait before a jump over a gap (a bar that fills), and the lock with the level a shaft face waits for.
    /// One layer with its own canvas; nothing is placed or written unless it is shown and its value changed.
    /// </summary>
    public sealed partial class HudController
    {
        private const float CueFade = 0.2f;
        /// <summary>Key caps of the key notices (F, O): 32 px with 15 px letters (24 and 13 read as about 19 and 10 at 1280 x 720).</summary>
        private const float CueKey = 32f;
        private const float CueGlyph = 20f;
        private const float CueEdge = 40f;
        private const float CueRefuseTime = 0.55f;
        private const float CueRefuseFade = 0.3f;
        private const float CueAirWait = 0.15f;
        private const float CueTile = 40f;
        private const float CueTagHeight = 28f;
        private const float CueBarWidth = 30f;
        private const float CuesBelowPixelsPerCell = 0.75f;
        private const int RefuseCeiling = 1;
        private const int RefuseLift = 2;
        private const int RefuseAir = 3;

        private sealed class Cue
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public bool Shown;
        }

        private RectTransform cueLayer;
        private Cue capFocus;
        private Cue cueTile;
        private Cue cueTag;
        private Cue cueArrow;
        private Cue cueRing;
        private Cue cueUnlock;
        private Cue cueRefuse;
        private Cue cueRecover;
        private Image tagMouse;
        private Image tagFill;
        private Text tagWord;
        private float tagWidth;
        private int tagFor = -1;
        private Image arrowImage;
        private int arrowSide;
        private Image ringImage;
        private UiKit.Bar unlockBar;
        private float unlockFill = -1f;
        private UpgradeDef unlockDef;
        private RectTransform refuseBar;
        private Image refuseLift;
        private Image refuseNo;
        private int refuseKind;
        private float refuseLeft;
        private bool airPending;
        private float airPendingAt;
        private int cueJumpSerial;
        private UiKit.Bar recoverBar;
        private float recoverFill = -1f;
        private double recoverFrom;
        private double recoverTo;
        private bool recovering;
        private string[] tagWords;
        private KeyHintState keyHints;
        private double lastMinerX;

        /// <summary>The pick's queue chip is under the pointer: its rings in the world are drawn brighter (the chip and its rings are one thing).</summary>
        public bool QueueChipHot;

        /// <summary>The key notices of a save from before the key change; null in a game that never needed them.</summary>
        public KeyHintState KeyHints
        {
            get { return keyHints; }
        }

        private void BuildCues()
        {
            // Over the world labels and the rail (it rings a rail button too), under the sheets; never takes a click.
            cueLayer = UiKit.Rect("Cues", root);
            UiKit.Stretch(cueLayer, 0, 0, 0, 0);
            UiKit.OwnCanvas(cueLayer, false);
            capFocus = KeyCue(GameAction.FocusPlayer, null, 0f, "miner");
            BuildTileCue();
            BuildTagCue();
            cueArrow = MakeCue("EdgeArrow");
            arrowImage = UiKit.Icon(cueArrow.Rt, UiKit.Ic("edge_arrow_180"), 24f, Theme.Bone);
            UiKit.Center(arrowImage.rectTransform, 0f, 0f, 24f, 24f);
            cueRing = MakeCue("Ring");
            ringImage = UiKit.Flat("Image", cueRing.Rt, Theme.Bone);
            ringImage.raycastTarget = false;
            if (ring56 != null)
            {
                ringImage.sprite = ring56;
                ringImage.type = Image.Type.Simple;
            }
            UiKit.Center(ringImage.rectTransform, 0f, 0f, PulseRing, PulseRing);
            // Money towards the hiring unlock, beside the button that will take it: a lock and one track (S6b 3).
            cueUnlock = MakeCue("Unlock");
            Image lockIcon = UiKit.Icon(cueUnlock.Rt, UiKit.Ic("lock", 16f), 16f, Theme.Mid);
            UiKit.Center(lockIcon.rectTransform, -52f, 0f, 16f, 16f);
            unlockBar = UiKit.MakeBar(cueUnlock.Rt, Theme.Amber);
            UiKit.Center(UiKit.BarRect(unlockBar), 4f, 0f, 80f, 4f);
            unlockDef = w.Defs.GetUpgrade("crew.recruit");
            BuildRefuseCue();
            cueRecover = MakeCue("Recover");
            recoverBar = UiKit.MakeBar(cueRecover.Rt, Theme.Bone);
            UiKit.Center(UiKit.BarRect(recoverBar), 0f, 0f, CueBarWidth, 4f);
            tagWords = new string[TutorialController.Steps];
            tagWords[TutorialController.Move] = Word("tut.verb_move", "이동", "Walk");
            tagWords[TutorialController.Dig] = w.StageRules
                ? loc.F("tut.step_hold", GameKeys.LabelOf(GameAction.DigHold))
                : Word("tut.verb_dig", "파기", "Dig");
            tagWords[TutorialController.Sell] = Word("tut.verb_sell", "팔기", "Sell");
            tagWords[TutorialController.Upgrade] = w.StageRules
                ? loc.T("tut.to_skills") : Word("tut.verb_upgrade", "강화", "Upgrade");
            tagWords[TutorialController.Unlock] = Word("tut.verb_unlock", "해금", "Unlock");
            tagWords[TutorialController.Deploy] = Word("tut.verb_deploy", "배치", "Place");
            BuildGuideCue();
            cueJumpSerial = w.Player.Motor.LastJumpTrySerial;
            lastMinerX = w.Player.Motor.X;
            if (DeviceSettings.KeyHints != 0 || GameBootstrap.HabitSession)
            {
                keyHints = new KeyHintState(DeviceSettings.KeyHints, GameBootstrap.HabitSession);
            }
        }

        /// <summary>A new key of the table until the table is merged into the data: the word in the language shown.</summary>
        internal string Word(string key, string korean, string english)
        {
            return loc.Has(key) ? loc.T(key) : (loc.IsKorean ? korean : english);
        }

        private Cue MakeCue(string name)
        {
            Cue c = new Cue();
            c.Rt = UiKit.Rect(name, cueLayer);
            UiKit.Place(c.Rt, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            c.Group = c.Rt.gameObject.AddComponent<CanvasGroup>();
            c.Group.blocksRaycasts = false;
            c.Group.interactable = false;
            c.Group.alpha = 0f;
            return c;
        }

        /// <summary>
        /// A key cap whose letter is the bound key's own label (GameKeys.Table), with what it does drawn beside it: an
        /// arrow pointing the way it goes (turned by `turn` degrees), or the glyph of the thing it opens.
        /// </summary>
        private Cue KeyCue(GameAction action, string arrow, float turn, string glyph)
        {
            Cue c = MakeCue("Key" + action);
            Image cap = UiKit.Keycap(c.Rt, GameKeys.LabelOf(action), Theme.Ink900Solid, Theme.Bone);
            Text letter = cap.GetComponentInChildren<Text>();
            letter.fontSize = Theme.F15;
            float width = Mathf.Max(CueKey, UiKit.KeycapWidth(letter) + 6f);
            UiKit.Center(cap.rectTransform, 0f, 0f, width, CueKey);
            UiKit.Outline(cap.transform, 4).color = MarkerEdge;
            if (arrow != null)
            {
                Image tri = UiKit.Icon(c.Rt, UiKit.Ic(arrow, 16f), 16f, Theme.Bone);
                Vector2 at = turn == 0f ? new Vector2(width * 0.5f + 10f, 0f) : new Vector2(-width * 0.5f - 10f, 0f);
                UiKit.Center(tri.rectTransform, at.x, at.y, 16f, 16f);
                tri.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn);
            }
            if (glyph != null)
            {
                Image icon = UiKit.Icon(c.Rt, UiKit.Ic(glyph, CueGlyph), CueGlyph, Theme.Bone);
                UiKit.Center(icon.rectTransform, -width * 0.5f - 6f - CueGlyph * 0.5f, 0f, CueGlyph, CueGlyph);
            }
            return c;
        }

        private void BuildTileCue()
        {
            cueTile = MakeCue("Tile");
            // A dashed square: three 8 x 2 dashes a side.
            for (int side = 0; side < 4; side++)
            {
                for (int i = 0; i < 3; i++)
                {
                    Image dash = UiKit.Flat("Dash", cueTile.Rt, Theme.Bone);
                    dash.raycastTarget = false;
                    float along = -CueTile * 0.5f + 6f + i * 14f;
                    float edge = CueTile * 0.5f - 1f;
                    if (side < 2)
                    {
                        UiKit.Center(dash.rectTransform, along, side == 0 ? edge : -edge, 8f, 2f);
                    }
                    else
                    {
                        UiKit.Center(dash.rectTransform, side == 2 ? edge : -edge, along, 2f, 8f);
                    }
                }
            }
        }

        /// <summary>The mouse (outline Mid, the asked button Bone) and one word, on a plate like a building's name.</summary>
        private void BuildTagCue()
        {
            cueTag = MakeCue("Tag");
            Image plate = UiKit.Control("Plate", cueTag.Rt, Theme.Ink800);
            plate.raycastTarget = false;
            UiKit.Stretch(plate.rectTransform, 0, 0, 0, 0);
            UiKit.Outline(plate.transform, 8).color = MarkerEdge;
            tagMouse = UiKit.Icon(cueTag.Rt, UiKit.Ic("mouse_body", 20f), 20f, Theme.Mid);
            tagFill = UiKit.Icon(cueTag.Rt, UiKit.Ic("mouse_fill_right", 20f), 20f, Theme.Bone);
            tagWord = UiKit.Lift(w.StageRules
                ? UiKit.Line(cueTag.Rt, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft)
                : UiKit.Bold(cueTag.Rt, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
            tagWord.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private void BuildRefuseCue()
        {
            cueRefuse = MakeCue("Refuse");
            // A light bar on a dark plate: read against the sky as well as against rock.
            Image plate = UiKit.Flat("Bar", cueRefuse.Rt, Theme.Ink900Solid);
            plate.raycastTarget = false;
            refuseBar = plate.rectTransform;
            UiKit.Center(refuseBar, 0f, 0f, 52f, 8f);
            Image bar = UiKit.Flat("Line", refuseBar, Theme.Bone);
            bar.raycastTarget = false;
            UiKit.Center(bar.rectTransform, 0f, 0f, 48f, 4f);
            refuseLift = UiKit.Icon(cueRefuse.Rt, UiKit.Ic("lift", 16f), 16f, Theme.Bone);
            UiKit.Center(refuseLift.rectTransform, -9f, 0f, 16f, 16f);
            refuseNo = UiKit.Icon(cueRefuse.Rt, UiKit.Ic("reject", 16f), 16f, Theme.Bone);
            UiKit.Center(refuseNo.rectTransform, 9f, 0f, 16f, 16f);
        }

        private void ShowCue(Cue c, bool on)
        {
            if (c.Shown == on)
            { return; }
            c.Shown = on;
            UiMotion.Alpha(c.Group, on ? 1f : 0f, CueFade, on ? Ease.OutCubic : Ease.InCubic);
        }

        private static void MoveCue(Cue c, float x, float y)
        {
            Vector2 at = new Vector2(Mathf.Round(x), Mathf.Round(y));
            if (c.Rt.anchoredPosition != at)
            {
                c.Rt.anchoredPosition = at;
            }
        }

        // ------------------------------------------------------------------ what the host tells the HUD about keys

        /// <summary>F or O was pressed: its notice is over, and so is answering old habits.</summary>
        public void NoteKeyUsed(GameAction action)
        {
            if (keyHints == null)
            { return; }
            int bit = action == GameAction.FocusPlayer ? KeyHints5.Focus : (action == GameAction.Automation ? KeyHints5.Automation : 0);
            if (bit != 0 && keyHints.Used(bit, UiTime.Now))
            {
                StoreKeyHints();
            }
        }

        private void StoreKeyHints()
        {
            DeviceSettings.KeyHints = keyHints.Bits;
            if (keyHints.HabitsEnded)
            {
                DeviceSettings.HabitSessions = 0;
            }
        }

        // ------------------------------------------------------------------ every frame

        private void UpdateCues(float dt, bool slow)
        {
            AgentMotor m = w.Player.Motor;
            WatchJumpTries(m);
            // The walk step is ended by the miner having walked (a right click sends him).
            if (Front.Tutorial.Step == TutorialController.Move)
            {
                Front.Tutorial.NoteMoved(System.Math.Abs(m.X - lastMinerX));
            }
            lastMinerX = m.X;
            if (keyHints != null && keyHints.Tick(UiTime.Now, dt))
            {
                StoreKeyHints();
            }
            bool zoomOk = host.CameraCtl.PixelsPerCell >= CuesBelowPixelsPerCell;
            bool world = zoomOk && chromeVisible && !host.MenuOpen && !w.DispatchOnly;
            int step = world ? Front.Tutorial.Step : -1;
            if (w.StageRules && (Front.StageFading || Front.StagePageOpen || Front.SystemOpen ||
                Front.ConfirmOpen || Front.ColonyMapOpen || w.StagePhase != StagePhase.Running ||
                w.ReturningToPost || Panels.Open != PanelId.None)) step = -1;
            bool hints = world && step < 0 && keyHints != null;
            int habit = hints ? keyHints.HabitKey : 0;
            bool focus = hints && (keyHints.Shows(KeyHints5.Focus) || habit == KeyHints5.Focus);
            if (refuseKind == RefuseAir && refuseLeft > 0f && !m.Airborne)
            {
                // Landed: the ground the bar said was missing is under the feet again (UC-14).
                refuseLeft = 0f;
            }
            bool refuse = refuseLeft > 0f && zoomOk;
            bool recover = m.Crouching && zoomOk;
            if (focus || refuse || recover)
            {
                Vector2 feet = WorldToCanvas(m.X, m.Y);
                Vector2 head = WorldToCanvas(m.X, m.Y + w.Defs.Balance.agentHeightMeters);
                if (focus)
                {
                    MoveCue(capFocus, feet.x - 36f, head.y + 76f);
                }
                if (refuse)
                {
                    PlaceRefuse(feet, head, dt);
                }
                if (recover)
                {
                    PlaceRecover(m, feet);
                }
            }
            if (!refuse && refuseLeft > 0f)
            {
                refuseLeft = 0f;
            }
            ShowCue(capFocus, focus);
            if (cueRefuse.Shown && !refuse)
            {
                cueRefuse.Shown = false;
                cueRefuse.Group.alpha = 0f;
            }
            if (recovering && !recover)
            {
                recovering = false;
                recoverFill = -1f;
            }
            ShowCue(cueRecover, recover);
            UpdateStepCues(step, m, slow, dt);
        }

        // Aim at the same exposed face a real left click would reach. Don't advertise a
        // hidden deposit, a spent patch, or a crack the player has already walked past.
        private bool FirstVisibleSeam(Vector2 area, out Vector2 spot)
        {
            spot = default;
            if (!(host is GameBootstrap boot) || boot.TerrainView == null) return false;
            int displayed = 0;
            for (int i = 0; i < w.LocalFinds.Count; i++)
            {
                var f = w.LocalFinds[i];
                if (f.Kind != FindKind.Seam || !w.Terrain.IsSolid(f.X, f.Y) ||
                    !boot.TerrainView.CanShowClue(f.X, f.Y)) continue;
                double x = (f.X + .5) * WorldConstants.CellSize, y = (f.Y + .5) * WorldConstants.CellSize;
                var mark = WorldToCanvas(x, y);
                if (mark.x < -32 || mark.x > area.x + 32 || mark.y < -32 || mark.y > area.y + 32) continue;
                if (w.StageNumber == 1 && ++displayed > 2) break;
                if (!StageDigAim.Resolve(w, w.Player, x, y, out long tx, out long ty, out _, out _, out _)) continue;
                var s = MiningTargeting.BuildShape(w, w.Player, w.Defs.GetTool(w.Player.ToolId), tx, ty);
                var hit = w.ExploreAimFind(s);
                if (hit.Kind != FindKind.Seam || hit.X != f.X || hit.Y != f.Y) continue;
                var target = WorldToCanvas((tx + .5) * WorldConstants.CellSize, (ty + .5) * WorldConstants.CellSize);
                if (target.x < CueEdge || target.x > area.x - CueEdge || target.y < 110 || target.y > area.y - 170)
                    continue;
                spot = target;
                return true;
            }
            return false;
        }

        /// <summary>Tile, word, edge arrow, ring and unlock track of the step that is up; all off outside the tutorial.</summary>
        private void UpdateStepCues(int step, AgentMotor m, bool slow, float dt)
        {
            bool frame = false;
            bool demo = false;
            bool haveTarget = false;
            Vector2 target = Vector2.zero;
            Vector2 demoStart = Vector2.zero;
            Vector2 demoEnd = Vector2.zero;
            bool tile = false;
            bool tag = false;
            bool arrow = false;
            bool ring = false;
            bool unlock = false;
            bool unlockStep = false;
            PanelId open = Panels.Open;
            Vector2 area = root.rect.size;
            // Stage hiring and upgrades live on the post screen, not in the legacy rails.
            if (w.StageRules && step > TutorialController.Upgrade) step = -1;
            // The first click may already be a dig. Use the face resolved by the input
            // system instead of hinting at a different tile or an unrelated walk command.
            if (w.StageRules && (step == TutorialController.Move || step == TutorialController.Dig) &&
                host is GameBootstrap game && game.ExploreAim(out long tx, out long ty))
            {
                if (!game.AimNearMagma && game.TerrainView != null && game.TerrainView.CanShowClue(tx, ty) &&
                    w.Player.PendingCount == 0 && !host.IsPaused)
                {
                    var at = WorldToCanvas((tx + .5) * WorldConstants.CellSize, (ty + .5) * WorldConstants.CellSize);
                    // Put the action on the side away from the player, clear of the ring and pointer.
                    SetTag(TutorialController.Dig, "mouse_fill_left", game.AimInReach
                        ? loc.T("tut.verb_dig")
                        : loc.IsKorean ? "이동 후 채굴" : loc.Current == Language.Japanese ? "移動して掘る" : "Walk & dig");
                    float side = at.x < WorldToCanvas(m.X, m.Y).x ? -1 : 1;
                    if (at.x < tagWidth + 34) side = 1;
                    if (at.x > area.x - tagWidth - 34) side = -1;
                    tag = at.x > 0 && at.x < area.x && at.y > 100 && at.y < area.y - 138;
                    MoveCue(cueTag, at.x + side * (24 + tagWidth * .5f), at.y + 32);
                }
                step = -1;
            }
            switch (step)
            {
                case TutorialController.Move:
                {
                    // Open space a little ahead of my miner: the right button and the word, where a click would send him.
                    Vector2 p = WorldToCanvas(m.X + (w.StageRules ? .75 : 1.5) * (m.Facing >= 0 ? 1 : -1), m.Y + w.Defs.Balance.agentHeightMeters * 0.5);
                    tag = true;
                    SetTag(step, "mouse_fill_right");
                    MoveCue(cueTag, p.x, p.y);
                    break;
                }
                case TutorialController.Dig:
                {
                    // The ground one step ahead of my miner, the tile a left click there would strike.
                    Vector2 p = WorldToCanvas(m.X + 0.6 * (m.Facing >= 0 ? 1 : -1), m.Y - 0.25);
                    if (w.StageRules && FirstVisibleSeam(area, out var seam)) p = seam;
                    tile = true;
                    tag = true;
                    MoveCue(cueTile, p.x, p.y);
                    SetTag(step, "mouse_fill_left");
                    float side = p.x + CueTile * .5f + Theme.S8 + tagWidth < area.x - Theme.S12 ? 1 : -1;
                    MoveCue(cueTag, p.x + side * (CueTile * .5f + Theme.S8 + tagWidth * .5f),
                        w.StageRules ? p.y + 46 : p.y);
                    break;
                }
                case TutorialController.Sell:
                {
                    // Continuous play routes the first trade to the office monitor.
                    if (w.ContinuousMining) break;
                    Facility hq = w.StageRules ? w.StageSalePoint : w.Facilities.HQ;
                    if (hq == null)
                    { break; }
                    Marker mk = MarkerOf(hq);
                    Vector2 p = WorldToCanvas(hq.x, hq.y + (mk != null ? mk.Height : 0f));
                    float halfLabel = 40f;
                    bool inView = p.x - halfLabel >= CueEdge && p.x + halfLabel <= area.x - CueEdge;
                    tag = true;
                    if (inView)
                    {
                        // On screen: the word moves onto the sale point and only now the mouse joins it.
                        SetTag(step, "mouse_fill_right");
                        target = new Vector2(p.x, p.y + MarkerPlateHeight + MarkerGap + MarkerBubble + Theme.S8 + CueTagHeight * 0.5f);
                        MoveCue(cueTag, target.x, target.y);
                    }
                    else
                    {
                        // Out of view: an arrow at that edge and the word, no mouse (the arrow is not a thing to click).
                        int side = p.x < area.x * 0.5f ? -1 : 1;
                        float y = Mathf.Clamp(p.y + 40f, 120f, area.y - 120f);
                        arrow = true;
                        if (side != arrowSide)
                        {
                            arrowSide = side;
                            arrowImage.sprite = UiKit.Ic(side < 0 ? "edge_arrow_180" : "edge_arrow_0");
                        }
                        SetTag(step, null);
                        MoveCue(cueArrow, side < 0 ? 28f : area.x - 28f, y);
                        target = new Vector2(side < 0 ? 28f : area.x - 28f, y);
                        MoveCue(cueTag, side < 0 ? 28f + 20f + tagWidth * 0.5f : area.x - 28f - 20f - tagWidth * 0.5f, y);
                    }
                    haveTarget = true;
                    break;
                }
                case TutorialController.Upgrade:
                {
                    if (w.StageRules)
                    {
                        RectTransform end = Front.StageEndRect;
                        if (end == null || !Front.PointsToReturn) break;
                        var c = ControlCentre(end);
                        SetTag(step, null);
                        tag = true;
                        MoveCue(cueTag, c.x, c.y - 54f);
                        break;
                    }
                    Facility st = Station();
                    // With the window open its one payable row is the cue (already amber): nothing more is drawn.
                    if (st == null || open == PanelId.Upgrades || open == PanelId.Skills)
                    { break; }
                    Marker mk = MarkerOf(st);
                    float height = MarkerPlateHeight + MarkerGap + MarkerBubble;
                    Vector2 p = WorldToCanvas(st.x, st.y + mk.Height) + new Vector2(0f, height * 0.5f);
                    if (p.x < CueEdge || p.x > area.x - CueEdge)
                    { break; }
                    ring = true;
                    tag = true;
                    haveTarget = true;
                    target = p;
                    SizeCueRing(height + 2f * PulseClear);
                    MoveCue(cueRing, p.x, p.y);
                    SetTag(step, "mouse_fill_right");
                    MoveCue(cueTag, p.x + (height + 2f * PulseClear) * 0.5f + Theme.S8 + tagWidth * 0.5f, p.y);
                    break;
                }
                case TutorialController.Unlock:
                {
                    // Beside the button that unlocks hiring; with its window open the price is there already.
                    if (open == PanelId.Recruit)
                    { break; }
                    unlockStep = true;
                    haveTarget = true;
                    target = ControlCentre(railButtons[RailRecruit].Rt);
                    if (slow || unlockFill < 0f)
                    {
                        long price = w.Upgrades.NextCost(unlockDef);
                        System.Numerics.BigInteger balance = w.Wallet.BalanceCents;
                        float t = price <= 0 || balance >= price ? 1f : (balance <= 0 ? 0f : (float)(long)balance / price);
                        if (Mathf.Abs(t - unlockFill) >= 0.0125f || (t >= 1f) != (unlockFill >= 1f))
                        {
                            unlockFill = t;
                            unlockBar.Set(t);
                        }
                    }
                    if (unlockFill >= 1f)
                    {
                        // The money is there: the track gives its place to the ring and the word of the click (as in the hire step).
                        ring = true;
                        tag = true;
                        Vector2 at = RingControl(railButtons[RailRecruit].Rt);
                        SetTag(step, "mouse_fill_left");
                        MoveCue(cueTag, at.x - RailButton * 0.5f - Theme.S12 - tagWidth * 0.5f, at.y);
                        break;
                    }
                    unlock = true;
                    Vector2 c = ControlCentre(railButtons[RailRecruit].Rt);
                    MoveCue(cueUnlock, c.x - RailButton * 0.5f - 64f, c.y);
                    break;
                }
                case TutorialController.Hire:
                {
                    if (open == PanelId.Recruit)
                    {
                        // In the open window the button is framed in its own shape, over the window: a circle round its
                        // long side was 190 px wide and half behind the sheet.
                        RectTransform hire = Panels.ProbeRect("recruit_hire");
                        if (hire != null && hire.gameObject.activeInHierarchy)
                        {
                            frame = true;
                            FrameControl(hire);
                        }
                        break;
                    }
                    ring = true;
                    haveTarget = true;
                    target = RingControl(railButtons[RailRecruit].Rt);
                    break;
                }
                case TutorialController.Deploy:
                {
                    tag = true;
                    SetTag(step, "mouse_drag");
                    if (open == PanelId.Crew)
                    {
                        // The list is open: the drag itself is shown from its first row (at most three times), and the
                        // word stands just left of the list, above the path of the shown drag.
                        bool path = DemoPath(m, area, out demoStart, out demoEnd);
                        demo = path && !DragDeploy.Active && !Panels.Crew.Deploy.Busy;
                        MoveCue(cueTag, area.x - Panels.CoveredFromRight - Theme.S12 - tagWidth * 0.5f, path ? demoStart.y + 44f : area.y - 220f);
                        break;
                    }
                    ring = true;
                    haveTarget = true;
                    Vector2 c = RingControl(railButtons[RailCrew].Rt);
                    target = c;
                    MoveCue(cueTag, c.x - RailButton * 0.5f - Theme.S12 - tagWidth * 0.5f, c.y);
                    break;
                }
            }
            ShowCue(cueTile, tile);
            ShowCue(cueTag, tag);
            ShowCue(cueArrow, arrow);
            ShowCue(cueRing, ring);
            ShowCue(cueUnlock, unlock);
            if (cueFrame != null)
            {
                ShowCue(cueFrame, frame);
            }
            TickGuide(step, m, haveTarget, target);
            TickDemo(demo, demoStart, demoEnd, dt);
            if (!unlockStep)
            {
                unlockFill = -1f;
            }
        }

        private Vector2 ControlCentre(RectTransform control)
        {
            Vector2 min;
            Vector2 max;
            UiKit.CornersIn(control, cueLayer, out min, out max);
            return (min + max) * 0.5f - cueLayer.rect.min;
        }

        private void SizeCueRing(float size)
        {
            SizeRing(cueRing.Rt, ringImage, size);
            if (ringImage.rectTransform.sizeDelta != cueRing.Rt.sizeDelta)
            {
                ringImage.rectTransform.sizeDelta = cueRing.Rt.sizeDelta;
            }
        }

        private Vector2 RingControl(RectTransform control)
        {
            Vector2 min;
            Vector2 max;
            UiKit.CornersIn(control, cueLayer, out min, out max);
            Vector2 c = (min + max) * 0.5f - cueLayer.rect.min;
            float size = Mathf.Max(max.x - min.x, max.y - min.y) + 12f;
            SizeCueRing(size);
            MoveCue(cueRing, c.x, c.y);
            return c;
        }

        /// <summary>The word of a step and the mouse button it asks for (null: the word alone). Laid out when either changed.</summary>
        private void SetTag(int step, string fill, string overrideText = null)
        {
            int key = step * 2 + (fill != null ? 1 : 0);
            string action = overrideText ?? tagWords[step];
            if (key == tagFor && tagWord.text == action)
            { return; }
            tagFor = key;
            tagWord.text = action;
            float word = Mathf.Ceil(tagWord.preferredWidth);
            bool mouse = fill != null;
            tagMouse.enabled = mouse;
            tagFill.enabled = mouse;
            float x = Theme.S8;
            if (mouse)
            {
                bool click = w.StageRules && (fill == "mouse_fill_left" || fill == "mouse_fill_right");
                tagFill.sprite = click ? UiKit.Ic("click_left") : UiKit.Ic(fill, 20f);
                tagFill.color = click ? Color.white : Theme.Bone;
                tagMouse.enabled = !click && fill != "mouse_drag";
                UiKit.TopLeft(tagMouse.rectTransform, x, 4f, 20f, 20f);
                float size = click ? 24f : 20f;
                UiKit.TopLeft(tagFill.rectTransform, x, (CueTagHeight - size) * .5f, size, size);
                var rt = tagFill.rectTransform;
                bool flip = click && fill == "mouse_fill_right";
                rt.localScale = new Vector3(flip ? -1 : 1, 1, 1);
                if (flip) rt.anchoredPosition += Vector2.right * size;
                x += size + Theme.S4;
            }
            UiKit.TopLeft(tagWord.rectTransform, x, 4f, word, 20f);
            tagWidth = x + word + Theme.S8;
            cueTag.Rt.sizeDelta = new Vector2(tagWidth, CueTagHeight);
        }

        // ------------------------------------------------------------------ a jump that did not happen (BACKLOG WM-7)

        private void WatchJumpTries(AgentMotor m)
        {
            if (m.LastJumpTrySerial != cueJumpSerial)
            {
                cueJumpSerial = m.LastJumpTrySerial;
                switch (m.LastJumpTry)
                {
                    case JumpTry.Started:
                        airPending = false;
                        refuseLeft = 0f;
                        break;
                    case JumpTry.NoHeadroom:
                    case JumpTry.NoFit:
                        Refuse(RefuseCeiling);
                        break;
                    case JumpTry.Airborne:
                    case JumpTry.NotGrounded:
                        // A press just before landing is kept and jumps on landing: only a press that came to nothing is marked.
                        airPending = true;
                        airPendingAt = UiTime.Now;
                        break;
                }
            }
            if (airPending && UiTime.Now - airPendingAt >= CueAirWait)
            {
                airPending = false;
                if (m.Airborne)
                {
                    Refuse(RefuseAir);
                }
            }
        }

        private void Refuse(int kind)
        {
            airPending = false;
            refuseKind = kind;
            refuseLeft = CueRefuseTime;
            bool lift = kind == RefuseLift;
            refuseBar.gameObject.SetActive(!lift);
            refuseLift.enabled = lift;
            refuseNo.enabled = lift;
            cueRefuse.Shown = true;
        }

        /// <summary>
        /// Where the reason is: the bar over the head is the ceiling it would hit (it dips once towards the head), the lift
        /// with a cross is the lift's lane, the bar under the feet is the ground that is not there. Holds, then fades.
        /// </summary>
        private void PlaceRefuse(Vector2 feet, Vector2 head, float dt)
        {
            float age = CueRefuseTime - refuseLeft;
            refuseLeft -= dt;
            float alpha = Mathf.Clamp01(refuseLeft / CueRefuseFade);
            if (cueRefuse.Group.alpha != alpha)
            {
                cueRefuse.Group.alpha = alpha;
            }
            float y;
            if (refuseKind == RefuseAir)
            {
                y = feet.y - 5f;
            }
            else if (refuseKind == RefuseLift)
            {
                y = head.y + 16f;
            }
            else
            {
                // 6 px over the head, dipping 4 px in the first 0.12 s; still when motion is reduced.
                float dip = DeviceSettings.ReduceMotion ? 0f : 4f * Mathf.Clamp01(1f - age / 0.12f);
                y = head.y + 6f + dip;
            }
            MoveCue(cueRefuse, feet.x, y);
            if (refuseLeft <= 0f)
            {
                cueRefuse.Shown = false;
            }
        }

        /// <summary>Waiting at an edge for the jump over the gap: the bar under the feet fills until it goes (no words).</summary>
        private void PlaceRecover(AgentMotor m, Vector2 feet)
        {
            double now = w.Clock.SimTime;
            if (!recovering)
            {
                recovering = true;
                recoverFrom = now;
                recoverTo = m.CrouchUntil;
            }
            double span = recoverTo - recoverFrom;
            float t = span <= 1e-6 ? 1f : Mathf.Clamp01((float)((now - recoverFrom) / span));
            if (Mathf.Abs(t - recoverFill) >= 0.03f || (t >= 1f && recoverFill < 1f))
            {
                recoverFill = t;
                recoverBar.Set(t);
            }
            MoveCue(cueRecover, feet.x, feet.y - 8f);
        }
    }
}
