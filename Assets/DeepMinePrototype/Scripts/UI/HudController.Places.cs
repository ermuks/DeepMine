using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// What the two buildings a new player needs are for, said over them in the world, and the pulse that points at a
    /// tutorial step's target (critique round 2, W1/W2; round 3, C3-C5). One marker system for the sale points and the
    /// upgrade station: a 44 px bubble with the building's glyph (the stall of 판매, the anvil of 강화) over a 13 px name
    /// plate. The bubble is shown until the player visited the building three times (sold there; opened 강화 by key,
    /// rail or a right click on the station), the plate alone for the first 20 minutes of play, and the whole marker
    /// again whenever it is relevant (a nearly full pack; an upgrade affordable with none bought for three minutes). The
    /// tutorial hides or forces them for its own steps; hidden when zoomed far out. Drawn on the world layer at a fixed
    /// size on screen, on whole pixels.
    /// </summary>
    public sealed partial class HudController
    {
        private const float MarkerBubble = 44f;
        private const float MarkerPlateHeight = 30f;
        private const float MarkerGap = 4f;
        private const float MarkerFade = 0.12f;
        /// <summary>Above the roof: the stack's foot this far over the top of the building's picture.</summary>
        private const float MarkerRoofGap = 0.06f;
        private const float MarkersBelowPixelsPerCell = 0.75f;
        private const int VisitsToLearn = 3;
        /// <summary>The name plates stay this long into a game (C4: "the first 20 minutes of play"), in game seconds.</summary>
        private const double PlatesForSeconds = 1200.0;
        private const double UpgradeIdleSeconds = 180.0;
        private const float RulesEvery = 0.5f;
        private const float PulseTime = 0.3f;
        private const float PulseScale = 1.35f;
        private const float PulseRing = 56f;
        /// <summary>The ring round a marker lies this far outside the bubble and plate (C5: it crossed the plate).</summary>
        private const float PulseClear = 10f;
        /// <summary>A 1 px Bone edge at 0.35 on the bubble and the plate: on the night sky their Ink800 is gone and only this keeps the shape (C3).</summary>
        private static readonly Color MarkerEdge = Theme.Seen(Theme.Bone, 0.35f);

        // What a marker shows.
        private const int MarkNone = 0;
        private const int MarkPlate = 1;
        private const int MarkFull = 2;

        private sealed class Marker
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public CanvasGroup BubbleGroup;
            public Facility F;
            public float Height;
            public float PlateWidth;
            public bool Shown;
            public int Look = -1;
            public bool Seen;
        }

        private readonly List<Marker> markers = new List<Marker>();
        private float rulesTimer;
        private int rulesStep = -2;
        private int markSale;
        private int markUpgrade;
        private int levelsBought = -1;
        private double lastBuyAt;
        // The player's own visits this session (C4): sales of my miner, and every time 강화 was opened. A game that has
        // run past the plates' 20 minutes starts as learnt.
        private int saleVisits = -1;
        private int stationVisits = -1;
        private PanelId visitSheet = PanelId.None;

        private RectTransform pulseLayer;
        private RectTransform pulseRing;
        private Image pulseRingImage;
        private RectTransform pulseRing2;
        private Image pulseRing2Image;
        private CanvasGroup pulseGroup;
        private System.Action pulseAgain;
        private int pulsesLeft;
        private Sprite ring40;
        private Sprite ring56;
        private Sprite ring88;
        // What the pulse is on: a facility's marker, a point on the ground, or a HUD control; the second ring only ever
        // on a facility (step 3 points at the rail button and at the station).
        private Facility pulseFacility;
        private Facility pulseFacility2;
        private bool pulseOnGround;
        private double pulseX;
        private double pulseY;
        private RectTransform pulseControl;

        private void BuildPlaces()
        {
            // Over the rail and the chips (it points at them too), under the sheets; never takes a click.
            pulseLayer = UiKit.Rect("Pulse", root);
            UiKit.Stretch(pulseLayer, 0, 0, 0, 0);
            UiKit.OwnCanvas(pulseLayer, false);
            pulseGroup = pulseLayer.gameObject.AddComponent<CanvasGroup>();
            pulseGroup.blocksRaycasts = false;
            pulseGroup.interactable = false;
            pulseGroup.alpha = 0f;
            ring40 = cat.Sprite("UIComponents/Ring40.png");
            ring56 = cat.Sprite("UIComponents/Ring56.png");
            ring88 = cat.Sprite("UIComponents/Ring88.png");
            pulseRingImage = MakePulseRing();
            pulseRing = pulseRingImage.rectTransform;
            pulseRing2Image = MakePulseRing();
            pulseRing2 = pulseRing2Image.rectTransform;
            pulseAgain = PulseAgain;
            pulseLayer.gameObject.SetActive(false);
        }

        private Image MakePulseRing()
        {
            Image ring = UiKit.Flat("Ring", pulseLayer, Theme.Bone);
            if (ring56 != null)
            {
                ring.sprite = ring56;
                ring.type = Image.Type.Simple;
            }
            ring.raycastTarget = false;
            UiKit.Place(ring.rectTransform, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PulseRing, PulseRing));
            return ring;
        }

        private Image MakeMarkerPlate(Transform parent)
        {
            if (w.StageRules)
            {
                Image sign = MineArt.ShiftPlate(parent);
                sign.name = "Plate";
                return sign;
            }
            Image plate = UiKit.Control("Plate", parent, Theme.Ink800);
            plate.raycastTarget = false;
            UiKit.Outline(plate.transform, 8).color = MarkerEdge;
            return plate;
        }

        /// <summary>A marker: bubble with the glyph, name plate under it; pivot at the plate's foot.</summary>
        private Marker MakeMarker(Facility f)
        {
            Marker m = new Marker();
            m.F = f;
            m.Rt = UiKit.Rect("Marker", worldLayer);
            UiKit.Place(m.Rt, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(MarkerBubble, MarkerPlateHeight + MarkerGap + MarkerBubble));
            m.Group = m.Rt.gameObject.AddComponent<CanvasGroup>();
            m.Group.blocksRaycasts = false;
            m.Group.interactable = false;
            m.Group.alpha = 0f;
            // Not named "Bubble": that name belongs to the speech bubbles (the PlayMode test looks them up by it).
            string glyph = f.kind == FacilityKind.UpgradeTerminal ? "upgrade" : w.ContinuousMining ? "backpack" : "sell";
            Image bubble = w.StageRules ? MineArt.ShiftEmblem(m.Rt, UiKit.Ic(glyph, Theme.IconRail))
                : UiKit.Pill("MarkerDisc", m.Rt, Theme.Ink800);
            bubble.name = "MarkerDisc";
            bubble.raycastTarget = false;
            UiKit.Place(bubble.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(MarkerBubble, MarkerBubble));
            m.BubbleGroup = bubble.gameObject.AddComponent<CanvasGroup>();
            m.BubbleGroup.blocksRaycasts = false;
            m.BubbleGroup.interactable = false;
            if (!w.StageRules)
            {
                bubble.sprite = UiKit.CircleSprite;
                bubble.type = Image.Type.Simple;
                Sprite ring = cat.Sprite("UIComponents/Ring44.png");
                if (ring != null)
                {
                    Image edge = UiKit.Flat("Edge", bubble.transform, MarkerEdge);
                    edge.sprite = ring;
                    edge.type = Image.Type.Simple;
                    edge.raycastTarget = false;
                    UiKit.Stretch(edge.rectTransform, 0, 0, 0, 0);
                }
                Image icon = UiKit.Icon(bubble.transform, UiKit.Ic(glyph, Theme.IconRail), Theme.IconRail, Theme.Bone);
                UiKit.Center(icon.rectTransform, 0f, 0f, Theme.IconRail, Theme.IconRail);
            }
            Image plate = MakeMarkerPlate(m.Rt);
            Text name = UiKit.Lift(UiKit.Line(plate.transform, loc.T("facility." + f.kind), Theme.F18, Theme.Bone, TextAnchor.MiddleCenter));
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            float width = Mathf.Ceil(TextWidth(name)) + 2f * Theme.S12;
            width += width % 2f;
            m.PlateWidth = width;
            UiKit.Stretch(name.rectTransform, 0, 0, 0, 0);
            UiKit.Place(plate.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(width, MarkerPlateHeight));
            // The top of the building's picture (the camp's gable, the terminal's roof), whatever its art.
            Sprite art = cat.Sprite(FacilityRenderer.SpriteOf(f.kind));
            m.Height = (art != null ? art.bounds.max.y : 2f) + MarkerRoofGap;
            m.Rt.gameObject.SetActive(false);
            return m;
        }

        /// <summary>A sale of my miner is a visit to the sale point (C4).</summary>
        private void NoteSaleVisit()
        {
            if (saleVisits >= 0 && saleVisits < VisitsToLearn)
            {
                saleVisits++;
                rulesTimer = 0f;
            }
        }

        /// <summary>강화 opened (U, the rail, a right click on the station that walks there and opens it): a visit (C4).</summary>
        private void NoteSheetVisit()
        {
            PanelId open = Panels.Open;
            if (open == visitSheet)
            { return; }
            visitSheet = open;
            if ((open == PanelId.Upgrades || open == PanelId.Skills) && stationVisits >= 0 && stationVisits < VisitsToLearn)
            {
                stationVisits++;
                rulesTimer = 0f;
            }
        }

        /// <summary>
        /// Twice a second: what the sale points and the station show. A game that has already run past the plates' 20
        /// minutes (loaded, or a language switch) counts as learnt; otherwise the visits are counted from here.
        /// </summary>
        private void UpdateMarkerRules()
        {
            int levels = 0;
            bool affordable = false;
            UpgradeDef[] defs = w.Defs.Upgrades;
            for (int i = 0; i < defs.Length; i++)
            {
                levels += w.Upgrades.Level(defs[i].id);
                if (!affordable && defs[i].category != "Automation" && w.Upgrades.CanBuy(defs[i]))
                {
                    affordable = true;
                }
            }
            double now = w.Clock.SimTime;
            if (saleVisits < 0)
            {
                bool learnt = now >= PlatesForSeconds;
                saleVisits = learnt ? VisitsToLearn : 0;
                stationVisits = learnt ? VisitsToLearn : 0;
            }
            if (levels != levelsBought)
            {
                levelsBought = levels;
                lastBuyAt = now;
            }
            int step = host.TutorialStep;
            bool plates = now < PlatesForSeconds;
            bool saleRelevant = saleVisits < VisitsToLearn || w.Player.Backpack.Fill01 >= 0.9f;
            bool upgradeRelevant = stationVisits < VisitsToLearn || (affordable && now - lastBuyAt >= UpgradeIdleSeconds);
            markSale = !w.ContinuousMining && step == TutorialController.Sell || saleRelevant ? MarkFull : (plates ? MarkPlate : MarkNone);
            markUpgrade = upgradeRelevant ? MarkFull : (plates ? MarkPlate : MarkNone);
            if (step >= 0 && step <= TutorialController.Sell)
            {
                // The steps before buying (walk, jump, dig, sell) never point at the station, but its name stays (round
                // 4, W1: the label vanished for those steps); the sell step points at the sale point (round 2, W1).
                markUpgrade = MarkPlate;
            }
            else if (step == TutorialController.Upgrade)
            {
                // The upgrade step can be done at the station: it is marked in full and ringed (C4, storyboard S6b 1).
                markUpgrade = MarkFull;
            }
        }

        /// <summary>Every frame while the world layer is up: markers follow their buildings on whole pixels.</summary>
        private void UpdatePlaces(float dt)
        {
            NoteSheetVisit();
            rulesTimer -= dt;
            // A tutorial step changes what is marked at once, not at the next half second.
            if (rulesTimer <= 0f || host.TutorialStep != rulesStep)
            {
                rulesStep = host.TutorialStep;
                rulesTimer = RulesEvery;
                UpdateMarkerRules();
            }
            bool zoomOk = host.CameraCtl.PixelsPerCell >= MarkersBelowPixelsPerCell;
            IList<Facility> all = w.Facilities.All;
            for (int i = 0; i < markers.Count; i++)
            {
                markers[i].Seen = false;
            }
            Vector2 area = root.rect.size;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                bool station = f.kind == FacilityKind.UpgradeTerminal;
                if (!station && !f.IsSalePoint)
                { continue; }
                Marker m = MarkerOf(f);
                m.Seen = true;
                int look = station ? markUpgrade : markSale;
                bool want = zoomOk && chromeVisible && look != MarkNone;
                Vector2 p = Vector2.zero;
                if (want)
                {
                    p = WorldToCanvas(f.x, f.y + m.Height);
                    want = p.x > -MarkerBubble && p.x < area.x + MarkerBubble && p.y > -MarkerBubble && p.y < area.y;
                }
                if (want)
                {
                    Vector2 at = new Vector2(Mathf.Round(p.x), Mathf.Round(p.y));
                    if (m.Rt.anchoredPosition != at)
                    {
                        m.Rt.anchoredPosition = at;
                    }
                    ShowBubble(m, look == MarkFull);
                }
                ShowMarker(m, want);
            }
            for (int i = 0; i < markers.Count; i++)
            {
                if (!markers[i].Seen)
                {
                    ShowMarker(markers[i], false);
                }
            }
            if (pulsesLeft > 0)
            {
                PlacePulse();
            }
        }

        private Marker MarkerOf(Facility f)
        {
            for (int i = 0; i < markers.Count; i++)
            {
                if (ReferenceEquals(markers[i].F, f))
                { return markers[i]; }
            }
            Marker m = MakeMarker(f);
            markers.Add(m);
            return m;
        }

        private void ShowMarker(Marker m, bool on)
        {
            if (m.Shown == on)
            { return; }
            m.Shown = on;
            if (on)
            {
                m.Rt.gameObject.SetActive(true);
            }
            UiMotion.Alpha(m.Group, on ? 1f : 0f, MarkerFade, on ? Ease.OutCubic : Ease.InCubic);
        }

        /// <summary>The bubble of a marker that is up: in full, or the name plate alone (C4). A marker coming up takes its look at once.</summary>
        private void ShowBubble(Marker m, bool on)
        {
            int look = on ? MarkFull : MarkPlate;
            if (m.Look == look)
            { return; }
            m.Look = look;
            UiMotion.Alpha(m.BubbleGroup, on ? 1f : 0f, m.Shown ? MarkerFade : 0f, on ? Ease.OutCubic : Ease.InCubic);
        }

        /// <summary>
        /// The start of a tutorial step points at its target once: a Bone ring that swells and fades, twice (2 x 300 ms).
        /// Step 1 digs the ground in front of my miner, step 2 sells at the sale point, step 3 buys an upgrade (the 강화
        /// button and the station's marker, both), steps 4 and 5 open 채용.
        /// </summary>
        public void PulseTutorialTarget(int step)
        {
            pulseFacility = null;
            pulseFacility2 = null;
            pulseOnGround = false;
            pulseControl = null;
            switch (step)
            {
                case 0:
                    PlayerAgent p = w.Player;
                    pulseOnGround = true;
                    pulseX = p.Motor.X + 0.6 * (p.Motor.Facing >= 0 ? 1 : -1);
                    pulseY = p.Motor.Y - 0.25;
                    break;
                case 1:
                    pulseFacility = w.Facilities.HQ;
                    break;
                case 2:
                    pulseControl = railButtons[RailUpgrades].Rt;
                    pulseFacility2 = Station();
                    break;
                case 3:
                case 4:
                    // Hiring is unlocked on the 채용 button itself now (its panel buys it, H3), and hired there.
                    pulseControl = railButtons[RailRecruit].Rt;
                    break;
                default:
                    return;
            }
            pulseRing2.gameObject.SetActive(pulseFacility2 != null);
            pulsesLeft = 2;
            pulseLayer.gameObject.SetActive(true);
            PulseAgain();
        }

        private Facility Station()
        {
            IList<Facility> all = w.Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].kind == FacilityKind.UpgradeTerminal)
                { return all[i]; }
            }
            return null;
        }

        private void PulseAgain()
        {
            if (pulsesLeft <= 0)
            {
                pulseLayer.gameObject.SetActive(false);
                return;
            }
            pulsesLeft--;
            pulseRing.localScale = Vector3.one;
            pulseRing2.localScale = Vector3.one;
            pulseGroup.alpha = 1f;
            PlacePulse();
            UiMotion.Scale(pulseRing, PulseScale, PulseTime, Ease.OutCubic);
            if (pulseFacility2 != null)
            {
                UiMotion.Scale(pulseRing2, PulseScale, PulseTime, Ease.OutCubic);
            }
            UiMotion.Alpha(pulseGroup, 0f, PulseTime, Ease.InCubic, 0f, pulseAgain);
        }

        /// <summary>The rings follow their targets while they play (the camera may move under a world target).</summary>
        private void PlacePulse()
        {
            if (pulseFacility2 != null)
            {
                PlaceRingOnMarker(pulseRing2, pulseRing2Image, pulseFacility2);
            }
            Vector2 at;
            if (pulseControl != null)
            {
                Vector2 min;
                Vector2 max;
                UiKit.CornersIn(pulseControl, pulseLayer, out min, out max);
                at = (min + max) * 0.5f - pulseLayer.rect.min;
                SizeRing(pulseRing, pulseRingImage, PulseRing);
                pulseRingImage.enabled = true;
            }
            else if (pulseFacility != null)
            {
                PlaceRingOnMarker(pulseRing, pulseRingImage, pulseFacility);
                return;
            }
            else if (pulseOnGround)
            {
                at = WorldToCanvas(pulseX, pulseY);
                SizeRing(pulseRing, pulseRingImage, PulseRing);
                pulseRingImage.enabled = true;
            }
            else
            {
                return;
            }
            pulseRing.anchoredPosition = new Vector2(Mathf.Round(at.x), Mathf.Round(at.y));
        }

        /// <summary>
        /// Round a marker: centred on what it shows (bubble and plate, or the plate alone), its radius half that height
        /// plus 10 px, so it never crosses the plate (C5).
        /// </summary>
        private void PlaceRingOnMarker(RectTransform ring, Image image, Facility f)
        {
            Marker m = MarkerOf(f);
            // No ring round a marker that is not up (a pulse asked for outside its tutorial step).
            if (image.enabled != m.Shown)
            {
                image.enabled = m.Shown;
            }
            float height = m.Look == MarkPlate ? MarkerPlateHeight : MarkerPlateHeight + MarkerGap + MarkerBubble;
            Vector2 at = WorldToCanvas(f.x, f.y + m.Height) + new Vector2(0f, height * 0.5f);
            SizeRing(ring, image, height + 2f * PulseClear);
            ring.anchoredPosition = new Vector2(Mathf.Round(at.x), Mathf.Round(at.y));
        }

        /// <summary>A 2 px ring drawn at its own size where there is one (40, 56, 88), else the nearest scaled.</summary>
        private void SizeRing(RectTransform ring, Image image, float size)
        {
            Sprite s = size >= 72f ? ring88 : (size <= 48f ? ring40 : ring56);
            if (s != null && image.sprite != s)
            {
                image.sprite = s;
            }
            Vector2 want = new Vector2(size, size);
            if (ring.sizeDelta != want)
            {
                ring.sizeDelta = want;
            }
        }
    }
}
