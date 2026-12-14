using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The "new applicant" signal on the rail (storyboard 4, S2b) and the two block words in the mine (storyboard 7.1).
    /// The badge keeps its place and size and says two things in two channels: round = applicants still come, square =
    /// arrivals stopped; gold fill with a thin ring = at least one resume not looked at, Bone = all looked at. An arrival
    /// plays once on the recruit glyph (RecruitSignalClock); nothing else on the rail moves for it, so the badge's old
    /// pop is retired here. #FFD54A is used for this signal and nowhere else (ledger D11 P6): money stays Amber.
    /// Driven from UpdateToasts, every frame: at rest it compares a few numbers and writes nothing.
    /// </summary>
    public sealed partial class HudController
    {
        /// <summary>The one gold of the interface: an applicant not looked at yet (D11 P6). Never a price.</summary>
        public static readonly Color NewApplicantGold = new Color(1f, 0xD5 / 255f, 0x4A / 255f, 1f);
        private const float RecruitGlowSize = 44f;
        private const float RecruitRingSize = 38f;
        /// <summary>A worker's level block is said beside its tile at most this often.</summary>
        private const float LevelBlockEvery = 8f;
        private const string RecruitStageKey = "recruit.stage";
        private const string CrewTierKey = "crew.tier";
        private const float BlockPlatePad = 8f;
        private const float BlockPlateHeight = 26f;

        /// <summary>
        /// Set while the player's hands are busy with something a flash would disturb (a drag from the crew list, the
        /// Esc panel): the arrival is played once when this goes false. Airborne is read here directly.
        /// </summary>
        public bool SignalsHeld;

        private readonly RecruitSignalClock recruitClock = new RecruitSignalClock();
        private RectTransform recruitGlyph;
        private Image recruitGlow;
        private Image recruitRing;
        private Image recruitBadgeRing;
        private RecruitBadgeView recruitBadgeShown;
        private bool recruitBadgeRead;
        private bool recruitSignalMoving;
        private int recruitStageShown;
        private int crewTierShown;
        private readonly CrewTierFirst crewTierFirst = new CrewTierFirst();
        private float levelBlockAt = float.NegativeInfinity;
        private static Sprite glowSprite;
        private static Sprite ringSprite;

        /// <summary>For tests and input probes: what the badge shows and whether the glyph is in its arrival play.</summary>
        public RecruitBadgeView RecruitBadgeLook
        {
            get { return recruitBadgeShown; }
        }

        public bool RecruitSignalMoving
        {
            get { return recruitSignalMoving; }
        }

        private void BuildRecruitSignal()
        {
            crewTierFirst.Reset(BestCrewTier(null));
            w.Progression.LevelUp += OnWorkerLevelUp;
            UiKit.UiButton b = railButtons[RailRecruit];
            if (b == null || b.Icon == null)
            { return; }
            recruitGlyph = b.Icon.rectTransform;
            // Behind the glyph: a soft round shine (no star glyph), and the thin ring that stays while one is unread.
            recruitGlow = SignalImage(b.Rt, GlowSprite(), RecruitGlowSize);
            recruitRing = SignalImage(b.Rt, RingSprite(), RecruitRingSize);
            recruitRing.transform.SetAsFirstSibling();
            recruitGlow.transform.SetAsFirstSibling();
            recruitGlow.canvasRenderer.SetAlpha(0f);
            recruitBadgeRing = recruitBadge.Root.GetComponent<Image>();
            w.Recruitment.ResumeArrived += OnResumeArrived;
            w.Recruitment.StageUnlocked += OnRecruitStage;
        }

        private static Image SignalImage(RectTransform cell, Sprite sprite, float size)
        {
            RectTransform rt = UiKit.Rect("Signal", cell);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = NewApplicantGold;
            img.raycastTarget = false;
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.Center(rt, 0f, 0f, size, size);
            rt.gameObject.SetActive(false);
            return img;
        }

        /// <summary>White round shine fading to nothing at its edge (tinted by the image).</summary>
        private static Sprite GlowSprite()
        {
            if (glowSprite == null)
            {
                glowSprite = RadialSprite(64, 0f, 0f);
            }
            return glowSprite;
        }

        /// <summary>A 2 px circle line at 38 px.</summary>
        private static Sprite RingSprite()
        {
            if (ringSprite == null)
            {
                ringSprite = RadialSprite(76, 36f, 4f);
            }
            return ringSprite;
        }

        /// <summary>ring 0: a disc whose alpha falls from the middle to the edge; else a line of that width at that radius.</summary>
        private static Sprite RadialSprite(int size, float ringRadius, float ringWidth)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            Color32[] px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a;
                    if (ringWidth > 0f)
                    {
                        a = Mathf.Clamp01(ringWidth * 0.5f + 0.5f - Mathf.Abs(d - ringRadius));
                    }
                    else
                    {
                        float k = Mathf.Clamp01(1f - d / c);
                        a = k * k;
                    }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private void OnResumeArrived(Resume r)
        {
            // On the open resume screen the card's own dot says it: no flash now and none later.
            recruitClock.Arrived(Panels != null && Panels.Open == PanelId.Recruit);
        }

        /// <summary>A recruit stage opened: once per stage, [recruit glyph][ore] and the level range. No sentence.</summary>
        private void OnRecruitStage(int from, int to)
        {
            recruitStageShown = to;
            ShowToast(RecruitStageKey, loc.F("recruit.stage_range", w.Recruitment.LevelMin(to), w.Recruitment.LevelMax(to)), Theme.Positive);
            DressToast(RecruitStageKey);
        }

        /// <summary>
        /// A worker grew into an ore stage nobody in the crew had: once per stage, [crew glyph][ore] "Lv 20" (S1b 2).
        /// Told apart from the recruit stage's toast by its first glyph. Every other level-up says nothing here.
        /// </summary>
        /// <summary>Capture runs only: the level-up notice as the sale would raise it.</summary>
        public void ProbeLevelUp(WorkerAgent a, int from, int to)
        {
            OnWorkerLevelUp(a, from, to);
        }

        private void OnWorkerLevelUp(WorkerAgent a, int from, int to)
        {
            ProgressionRules rules = w.Defs.Progression;
            int tier = rules.TierOfLevel(to);
            if (!crewTierFirst.Candidate(rules.TierOfLevel(from), tier))
            { return; }
            if (!crewTierFirst.Reached(tier, BestCrewTier(a)))
            { return; }
            crewTierShown = tier;
            ShowToast(CrewTierKey, "Lv " + rules.RequiredLevelOfTier(tier).ToString(CultureInfo.InvariantCulture), Theme.Positive);
            DressToast(CrewTierKey);
        }

        /// <summary>The highest ore stage in the crew, leaving one worker out. Walked when the mine is loaded and when a stage may be new.</summary>
        private int BestCrewTier(WorkerAgent except)
        {
            int best = 0;
            System.Collections.Generic.List<WorkerAgent> crew = w.Crew.Workers;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                if (!ReferenceEquals(a, except) && !a.Dismissed && a.Tier > best)
                {
                    best = a.Tier;
                }
            }
            return best;
        }

        /// <summary>
        /// The pictures of a stage toast (recruit glyph or crew glyph, then the stage's ore). Also called when a toast
        /// held back by the system panel comes out: it was written as plain words then (code review L1).
        /// </summary>
        private void DressToast(string key)
        {
            bool recruit = key == RecruitStageKey;
            MaterialDef ore = CrewLadderLogic.OreOfTier(w.Defs, recruit ? CrewLadderLogic.TierOfStage(w.Defs.Progression, recruitStageShown) : crewTierShown);
            Toast t = FindToast(key);
            if (t == null)
            { return; }
            t.Icon.sprite = UiKit.Ic(recruit ? "recruit" : "crew", Theme.IconInline);
            t.Icon.color = Theme.Bone;
            Sprite sprite = ore != null ? host.Catalog.Sprite(ore.IconPath) ?? host.Catalog.Sprite("Resources/" + ore.Key + ".png") : null;
            if (sprite == null)
            { return; }
            if (t.Icon2 == null)
            {
                t.Icon2 = UiKit.Icon(t.Content, sprite, Theme.IconInline, Color.white);
            }
            t.Icon2.sprite = sprite;
            t.Icon2.gameObject.SetActive(true);
            // The ore stands between the glyph and the range: the text and the toast move right by its width.
            float shift = Theme.IconInline + Theme.S4;
            UiKit.TopLeft(t.Icon2.rectTransform, ToastTextX, (t.Height - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
            t.Text.rectTransform.anchoredPosition += new Vector2(shift, 0f);
            t.Natural += shift;
            LayoutToastWidths();
            RestackToasts();
        }

        private void TickRecruitSignal(float dt)
        {
            if (Panels != null)
            {
                Panels.TickRecruitScreen(dt);
            }
            if (recruitGlyph == null)
            { return; }
            if (!chromeVisible)
            {
                // Hidden mid-play: the glyph is not left turned for when the HUD comes back (code review L4).
                if (recruitSignalMoving)
                {
                    StillRecruitGlyph();
                }
                return;
            }
            if (slowFrame || !recruitBadgeRead)
            {
                RecruitBadgeView v = new RecruitBadgeView();
                v.Square = w.Recruitment.QueueState() == ResumeQueueState.Stopped;
                v.Unseen = w.Recruitment.Unlocked && w.Recruitment.UnseenCount() > 0;
                if (!recruitBadgeRead || !v.Same(recruitBadgeShown))
                {
                    recruitBadgeRead = true;
                    recruitBadgeShown = v;
                    Sprite shape = v.Square ? UiKit.R4 : UiKit.PillSprite;
                    recruitBadgeRing.sprite = shape;
                    recruitBadge.Pill.sprite = shape;
                    recruitBadge.Pill.color = v.Unseen ? NewApplicantGold : Theme.BadgeFill;
                    recruitRing.gameObject.SetActive(v.Unseen);
                }
            }
            bool covered = Front != null && Front.SystemOpen;
            // The system panel covers the sheet: no reading time counts under it, and the signal waits for it to close.
            Panels.RecruitCovered = covered;
            RecruitSignalClock.ReduceMotion = DeviceSettings.ReduceMotion;
            // DragDeploy.Active covers the part of a crew drag that is still over the sheet (ExternalDrag starts outside it).
            bool busy = SignalsHeld || covered || DragDeploy.Active || host.CameraCtl.ExternalDrag || (w.Player != null && w.Player.Motor.Airborne);
            RecruitSignalPose p = recruitClock.Step(UiTime.Now, busy, recruitBadgeShown.Unseen, RecruitSignalClock.ReduceMotion);
            if (p.Moving)
            {
                if (!recruitSignalMoving)
                {
                    recruitSignalMoving = true;
                    recruitGlow.gameObject.SetActive(true);
                }
                recruitGlyph.localScale = new Vector3(p.Scale, p.Scale, 1f);
                recruitGlyph.localEulerAngles = new Vector3(0f, 0f, p.Degrees);
                recruitGlow.canvasRenderer.SetAlpha(p.Glow);
            }
            else if (recruitSignalMoving)
            {
                StillRecruitGlyph();
            }
        }

        private void StillRecruitGlyph()
        {
            recruitSignalMoving = false;
            recruitGlyph.localScale = Vector3.one;
            recruitGlyph.localEulerAngles = Vector3.zero;
            recruitGlow.canvasRenderer.SetAlpha(0f);
            recruitGlow.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ block words (storyboard 7.1 frame 3)

        /// <summary>
        /// A word beside ground that did not give, shaped by its cause: my miner's tool (pickaxe + "강도 3 필요") or a
        /// worker's level (lock + ore + "Lv 10"). Never the shared "upgrade crew power" sentence: power does not open
        /// ore for workers any more. False: no such cause at that cell (the caller says what it said before).
        /// </summary>
        private bool BlockFloat(bool player, int hardBlocked, int levelBlocked, long cellX, long cellY)
        {
            BlockMessage m = BlockMessageLogic.Select(w, player, hardBlocked, levelBlocked, cellX, cellY);
            if (m.Kind == BlockMessageKind.None)
            { return false; }
            double x = (cellX + 0.5) * WorldConstants.CellSize;
            double y = (cellY + 0.5) * WorldConstants.CellSize + 0.1;
            if (m.Kind == BlockMessageKind.NeedPower || m.Kind == BlockMessageKind.NeedStage)
            {
                float last;
                if (floatShownAt.TryGetValue("block.power", out last) && UiTime.Now - last < FloatThrottle)
                { return true; }
                floatShownAt["block.power"] = UiTime.Now;
                // Stage rules: the strength is the stage's, so the word names the stage whose unlock breaks this ground.
                int opens = m.Kind == BlockMessageKind.NeedStage ? m.Need : StageThatBreaks(m.Need);
                string word = opens > 0 ? loc.F("stage.need_unlock", opens) : loc.F("upgrade.need_power", m.Need);
                FloatText f = SpawnFloatGet(x, y, word, Theme.Danger, 1.8f);
                FloatIcons(f, UiKit.Ic("pickaxe", Theme.IconSmall), Theme.Danger, null);
                return true;
            }
            if (UiTime.Now - levelBlockAt < LevelBlockEvery || !FloatRoom(false) || UnderHud(WorldToCanvas(x, y)))
            { return true; }
            levelBlockAt = UiTime.Now;
            MaterialDef ore = CrewLadderLogic.OreOfTier(w.Defs, m.Tier);
            Sprite oreSprite = ore != null ? host.Catalog.Sprite(ore.IconPath) ?? host.Catalog.Sprite("Resources/" + ore.Key + ".png") : null;
            FloatText lf = SpawnFloatGet(x, y, "Lv " + m.Need.ToString(CultureInfo.InvariantCulture), Theme.Bone, 2.2f);
            FloatIcons(lf, UiKit.Ic("lock", Theme.IconSmall), Theme.Bone, oreSprite);
            return true;
        }

        /// <summary>Stage rules: the first stage after this one whose pickaxe breaks this hardness (0: not stage rules, or none).</summary>
        private int StageThatBreaks(int hardness)
        {
            if (w.Stage == null)
            { return 0; }
            for (int n = w.StageNumber + 1; n <= w.StageNumber + 64; n++)
            {
                if (w.StagePower(n) >= hardness)
                { return n; }
            }
            return 0;
        }

        /// <summary>For capture runs: the block message of this cell as a strike there would raise it.</summary>
        public bool ProbeBlockFloat(bool player, long cellX, long cellY)
        {
            return BlockFloat(player, player ? 1 : 0, player ? 0 : 1, cellX, cellY);
        }

        /// <summary>Spawns a float and returns it (null when there was no room for one).</summary>
        private FloatText SpawnFloatGet(double x, double y, string text, Color color, float life)
        {
            int before = floats.Count;
            SpawnFloat(x, y, text, color, life, false, -1);
            return floats.Count > before ? floats[floats.Count - 1] : null;
        }

        /// <summary>One or two 16 px pictures before a float's word (they rise and fade with it).</summary>
        private void FloatIcons(FloatText f, Sprite first, Color firstTint, Sprite second)
        {
            if (f == null)
            { return; }
            float half = f.Half;
            float x = -half - Theme.S4 - Theme.IconSmall * 0.5f;
            if (second != null)
            {
                f.IconB = FloatIcon(f, f.IconB, second, Color.white, x);
                x -= Theme.IconSmall + 2f;
            }
            f.IconA = FloatIcon(f, f.IconA, first, firstTint, x);
            // Kept inside the safe box with its pictures: they stand left of the word.
            float pictures = (second != null ? 2f : 1f) * (Theme.IconSmall + 2f) + Theme.S4;
            f.Half = half + pictures + BlockPlatePad;
            // A plate under word and pictures: 13 px letters alone were lost over buildings and faces (UB-1).
            if (f.Plate == null)
            {
                f.Plate = UiKit.Control("Plate", worldLayer, Theme.Ink800);
                f.Plate.raycastTarget = false;
                f.Plate.rectTransform.anchorMin = Vector2.zero;
                f.Plate.rectTransform.anchorMax = Vector2.zero;
                f.PlateEdge = UiKit.Outline(f.Plate.transform, 8);
                f.PlateEdge.color = MarkerEdge;
            }
            int textAt = f.Text.rectTransform.GetSiblingIndex();
            if (f.Plate.rectTransform.GetSiblingIndex() > textAt)
            {
                f.Plate.rectTransform.SetSiblingIndex(textAt);
            }
            f.Plate.rectTransform.sizeDelta = new Vector2(2f * half + pictures + 2f * BlockPlatePad, BlockPlateHeight);
            f.PlateX = Mathf.Round(-pictures * 0.5f);
            f.Plate.canvasRenderer.SetAlpha(1f);
            f.PlateEdge.canvasRenderer.SetAlpha(1f);
            f.Plate.gameObject.SetActive(true);
            PlaceFloat(f, root.rect.size);
        }

        private static Image FloatIcon(FloatText f, Image img, Sprite sprite, Color tint, float x)
        {
            if (img == null)
            {
                img = UiKit.Icon(f.Text.transform, sprite, Theme.IconSmall, tint);
            }
            img.sprite = sprite;
            img.color = tint;
            img.canvasRenderer.SetAlpha(1f);
            UiKit.Center(img.rectTransform, x, 0f, Theme.IconSmall, Theme.IconSmall);
            img.gameObject.SetActive(true);
            return img;
        }
    }
}
