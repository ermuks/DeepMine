using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// When a step's cue comes up far from my miner (where the eyes are), one small arrow leaves him towards it, once:
    /// 0.35 s after the step began (the result of the last action is seen first), 0.7 s on its way, then gone. With
    /// motion reduced it does not travel: it stands beside the miner, pointing, for 1.2 s. Pure timing, no UI.
    /// </summary>
    public static class CueGuide
    {
        /// <summary>Canvas units between my miner and the cue from which the arrow is sent (about 10 degrees at 60 cm from a 24 inch 1080p screen).</summary>
        public const float MinDistance = 400f;
        public const float Delay = 0.35f;
        public const float Travel = 0.7f;
        public const float StillHold = 1.2f;
        public const float FadeIn = 0.1f;
        public const float FadeOut = 0.2f;
        /// <summary>It starts this far out from the miner's middle and stops this short of the cue (it never covers either).</summary>
        public const float StartOut = 72f;
        public const float StopShort = 64f;

        public static bool Wanted(Vector2 from, Vector2 to)
        {
            return (to - from).sqrMagnitude >= MinDistance * MinDistance;
        }

        /// <summary>age: seconds since the step's cue came up. False once it is over. along: 0 at the miner, 1 at the cue.</summary>
        public static bool Pose(float age, bool reduceMotion, out float along, out float alpha)
        {
            along = 0f;
            alpha = 0f;
            float t = age - Delay;
            float life = reduceMotion ? StillHold : Travel;
            if (t >= life)
            { return false; }
            if (t < 0f)
            { return true; }
            if (!reduceMotion)
            {
                float k = t / Travel;
                along = k * k * (3f - 2f * k);
            }
            alpha = Mathf.Min(Mathf.Clamp01(t / FadeIn), Mathf.Clamp01((life - t) / FadeOut));
            return true;
        }
    }

    /// <summary>
    /// The drag of a crew row into the mine, shown instead of described (storyboard S3 frame 6, lead decision: the
    /// tutorial's place step is the demonstration, no flag in the save): a held portrait leaves the first row and goes
    /// to a place in the mine in 0.8 s, at most three times. Pure timing, no UI.
    /// </summary>
    public static class DeployDemo
    {
        public const int Loops = 3;
        public const float Appear = 0.3f;
        public const float Travel = 0.8f;
        public const float Rest = 0.35f;
        public const float Gap = 0.9f;
        public const float Cycle = Appear + Travel + Rest + Gap;
        /// <summary>After this much play time nothing more is shown.</summary>
        public const float Total = Loops * Cycle - Gap;

        /// <summary>age: seconds the demonstration has been on screen. False when its three runs are over.</summary>
        public static bool Pose(float age, out float along, out float alpha)
        {
            along = 0f;
            alpha = 0f;
            if (age < 0f || age >= Total)
            { return false; }
            float t = age - Mathf.Floor(age / Cycle) * Cycle;
            if (t < Appear)
            {
                alpha = t / Appear;
            }
            else if (t < Appear + Travel)
            {
                float k = (t - Appear) / Travel;
                along = k * k * (3f - 2f * k);
                alpha = 1f;
            }
            else if (t < Appear + Travel + Rest)
            {
                along = 1f;
                alpha = 1f - (t - Appear - Travel) / Rest;
            }
            else
            {
                along = 1f;
            }
            return true;
        }
    }

    /// <summary>
    /// The step cues that are not a ring or a word (HudController.Cues): the arrow that leads the eye from my miner to a
    /// far cue, the frame round a button inside an open window (a ring drawn under the window was half hidden), and the
    /// shown drag of the place step. The last two are drawn over the sheets, in a layer made when first needed.
    /// </summary>
    public sealed partial class HudController
    {
        private const int DemoDashes = 7;
        private const float DemoGhostAlpha = 1f;

        private RectTransform cueTop;
        private Cue cueFrame;
        private Cue cueGuide;
        private RectTransform guideArrow;
        private int guideStep = -2;
        private bool guideArmed;
        private bool guideOn;
        private float guideSince;
        private float guideAngle = float.NaN;
        private Cue cueDemo;
        private RectTransform demoGhost;
        private CanvasGroup demoStill;
        private readonly RectTransform[] demoDashes = new RectTransform[DemoDashes];
        private RectTransform demoHead;
        private float demoAge;
        private Vector2 demoFrom;
        private Vector2 demoTo;
        private bool demoLaid;
        private static Sprite handSprite;

        /// <summary>Capture runs and tests: the arrow is on its way, the drag is being shown, and how long it has played.</summary>
        public bool GuideShown
        {
            get { return guideOn; }
        }

        public bool DeployDemoShown
        {
            get { return cueDemo != null && cueDemo.Shown; }
        }

        public float DeployDemoAge
        {
            get { return demoAge; }
        }

        public bool StepFrameShown
        {
            get { return cueFrame != null && cueFrame.Shown; }
        }

        private void BuildGuideCue()
        {
            cueGuide = MakeCue("Guide");
            Image disc = UiKit.Flat("Disc", cueGuide.Rt, Theme.Ink800);
            disc.sprite = UiKit.CircleSprite;
            disc.raycastTarget = false;
            UiKit.Center(disc.rectTransform, 0f, 0f, 32f, 32f);
            Image arrow = UiKit.Icon(cueGuide.Rt, UiKit.Ic("edge_arrow_0"), 24f, Theme.Bone);
            guideArrow = arrow.rectTransform;
            UiKit.Center(guideArrow, 0f, 0f, 24f, 24f);
        }

        /// <summary>Over the sheets and popovers, under the system panel and the questions; never takes a click.</summary>
        private RectTransform TopCues()
        {
            if (cueTop == null)
            {
                cueTop = UiKit.Rect("CuesTop", root);
                UiKit.Stretch(cueTop, 0, 0, 0, 0);
                UiKit.OwnCanvas(cueTop, false);
                Transform front = root.Find("Front");
                if (front != null)
                {
                    cueTop.SetSiblingIndex(front.GetSiblingIndex());
                }
            }
            return cueTop;
        }

        private Cue MakeTopCue(string name)
        {
            Cue c = MakeCue(name);
            c.Rt.SetParent(TopCues(), false);
            return c;
        }

        /// <summary>A frame round a control in an open window: its own shape, 6 px clear of it, drawn over the window.</summary>
        private void FrameControl(RectTransform control)
        {
            if (cueFrame == null)
            {
                cueFrame = MakeTopCue("Frame");
                Image frame = UiKit.EdgeFrame(cueFrame.Rt);
                frame.color = Theme.Bone;
            }
            Vector2 min;
            Vector2 max;
            UiKit.CornersIn(control, cueTop, out min, out max);
            Vector2 size = new Vector2(Mathf.Round(max.x - min.x) + 12f, Mathf.Round(max.y - min.y) + 12f);
            if (cueFrame.Rt.sizeDelta != size)
            {
                cueFrame.Rt.sizeDelta = size;
            }
            Vector2 c = (min + max) * 0.5f - cueTop.rect.min;
            MoveCue(cueFrame, c.x, c.y);
        }

        /// <summary>Once per step: armed when the step changes, sent when its cue has a place far from my miner.</summary>
        private void TickGuide(int step, AgentMotor m, bool haveTarget, Vector2 target)
        {
            // The step the tutorial is at, not the one drawn: zooming out or hiding the HUD and coming back sends no second arrow.
            int real = Front.Tutorial.Step;
            if (real != guideStep)
            {
                guideStep = real;
                guideArmed = real >= 0;
                guideOn = false;
                demoAge = 0f;
            }
            if (!guideArmed && !guideOn)
            {
                if (cueGuide.Shown)
                {
                    cueGuide.Shown = false;
                    cueGuide.Group.alpha = 0f;
                }
                return;
            }
            Vector2 from = WorldToCanvas(m.X, m.Y + w.Defs.Balance.agentHeightMeters * 0.5);
            if (guideArmed && haveTarget)
            {
                guideArmed = false;
                guideOn = CueGuide.Wanted(from, target);
                guideSince = UiTime.Now;
            }
            float along = 0f;
            float alpha = 0f;
            if (guideOn && (!haveTarget || !CueGuide.Pose(UiTime.Now - guideSince, DeviceSettings.ReduceMotion, out along, out alpha)))
            {
                guideOn = false;
            }
            if (!guideOn)
            {
                alpha = 0f;
            }
            cueGuide.Shown = alpha > 0f;
            if (cueGuide.Group.alpha != alpha)
            {
                cueGuide.Group.alpha = alpha;
            }
            if (alpha <= 0f)
            { return; }
            Vector2 d = target - from;
            float length = d.magnitude;
            Vector2 dir = d / Mathf.Max(1f, length);
            Vector2 at = from + dir * Mathf.Lerp(CueGuide.StartOut, Mathf.Max(CueGuide.StartOut, length - CueGuide.StopShort), along);
            MoveCue(cueGuide, at.x, at.y);
            float angle = Mathf.Round(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            if (angle != guideAngle)
            {
                guideAngle = angle;
                guideArrow.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        /// <summary>
        /// Where the shown drag starts and ends: the first row's portrait, and a place in the mine left of the sheet
        /// (beside my miner when he is in view there). False while there is no row to show it on.
        /// </summary>
        private bool DemoPath(AgentMotor m, Vector2 area, out Vector2 from, out Vector2 to)
        {
            from = Vector2.zero;
            to = Vector2.zero;
            CrewList list = Panels.Crew;
            if (list == null || list.Deploy == null)
            { return false; }
            RectTransform row = list.RowRect(0);
            if (row == null || !row.gameObject.activeInHierarchy)
            { return false; }
            Rect r = list.Deploy.CanvasRect(row);
            from = new Vector2(r.xMin + CrewList.PortraitCentreX, r.center.y);
            float sheetLeft = area.x - Panels.CoveredFromRight;
            Vector2 feet = WorldToCanvas(m.X, m.Y);
            float body = WorldToCanvas(m.X, m.Y + w.Defs.Balance.agentHeightMeters).y - feet.y;
            bool minerSeen = feet.x > 160f && feet.x < sheetLeft - 280f && feet.y > 160f && feet.y < area.y - 200f;
            to = minerSeen ? new Vector2(feet.x + Mathf.Max(96f, body * 0.9f), feet.y + body * 0.5f) : new Vector2(sheetLeft - 240f, Mathf.Clamp(from.y - 180f, 180f, area.y - 200f));
            to.x = Mathf.Min(to.x, sheetLeft - 120f);
            return true;
        }

        private void BuildDemo()
        {
            cueDemo = MakeTopCue("DeployDemo");
            // Anchored like every cue; its pieces are placed in canvas units from the bottom left themselves.
            cueDemo.Rt.anchoredPosition = Vector2.zero;
            RectTransform still = UiKit.Rect("Still", cueDemo.Rt);
            demoStill = still.gameObject.AddComponent<CanvasGroup>();
            demoStill.blocksRaycasts = false;
            demoStill.alpha = 0f;
            for (int i = 0; i < DemoDashes; i++)
            {
                Image dash = UiKit.Flat("Dash", still, Theme.Bone);
                dash.raycastTarget = false;
                demoDashes[i] = dash.rectTransform;
                demoDashes[i].sizeDelta = new Vector2(14f, 3f);
            }
            Image head = UiKit.Icon(still, UiKit.Ic("edge_arrow_0"), 24f, Theme.Bone);
            demoHead = head.rectTransform;
            demoHead.sizeDelta = new Vector2(24f, 24f);
            demoGhost = UiKit.Rect("Held", cueDemo.Rt);
            demoGhost.sizeDelta = new Vector2(40f, 40f);
            Image disc = UiKit.Flat("Disc", demoGhost, Theme.Ink900Solid);
            disc.sprite = UiKit.CircleSprite;
            disc.raycastTarget = false;
            UiKit.Stretch(disc.rectTransform, 0, 0, 0, 0);
            Image who = UiKit.Icon(demoGhost, UiKit.Ic("crew"), 24f, Theme.Bone);
            UiKit.Center(who.rectTransform, 0f, 0f, 24f, 24f);
            if (handSprite == null)
            {
                // The closed hand of the pointer itself (UiCursor): what the player's own pointer turns into on a row.
                UiCursor.Init();
                Texture2D t = UiCursor.Grab.Texture;
                handSprite = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
            }
            Image hand = UiKit.Flat("Hand", demoGhost, Color.white);
            hand.sprite = handSprite;
            hand.raycastTarget = false;
            UiKit.Center(hand.rectTransform, 14f, -14f, 32f, 32f);
        }

        /// <summary>The still form (motion reduced): dashes from the row to the place and an arrow head there. Laid out when either end moved.</summary>
        private void LayDemoStill(Vector2 from, Vector2 to)
        {
            if (demoLaid && from == demoFrom && to == demoTo)
            { return; }
            demoLaid = true;
            demoFrom = from;
            demoTo = to;
            Vector2 d = to - from;
            float length = Mathf.Max(1f, d.magnitude);
            Vector2 dir = d / length;
            Quaternion turn = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            float first = 24f;
            float last = length - 30f;
            for (int i = 0; i < DemoDashes; i++)
            {
                float along = Mathf.Lerp(first, last, DemoDashes > 1 ? (float)i / (DemoDashes - 1) : 0f);
                Vector2 p = from + dir * along;
                demoDashes[i].anchoredPosition = new Vector2(Mathf.Round(p.x), Mathf.Round(p.y));
                demoDashes[i].localRotation = turn;
            }
            demoHead.anchoredPosition = new Vector2(Mathf.Round(to.x), Mathf.Round(to.y));
            demoHead.localRotation = turn;
        }

        /// <summary>on: the crew list is open in the place step, a row is there and nobody is dragging.</summary>
        private void TickDemo(bool on, Vector2 from, Vector2 to, float dt)
        {
            if (!on)
            {
                if (cueDemo != null && cueDemo.Shown)
                {
                    cueDemo.Shown = false;
                    cueDemo.Group.alpha = 0f;
                }
                return;
            }
            if (cueDemo == null)
            {
                BuildDemo();
            }
            bool still = DeviceSettings.ReduceMotion;
            float along = 0f;
            float alpha = 1f;
            bool shown = still;
            if (!still)
            {
                shown = DeployDemo.Pose(demoAge, out along, out alpha);
                demoAge += dt;
            }
            if (shown != cueDemo.Shown)
            {
                cueDemo.Shown = shown;
            }
            float all = shown ? (still ? DemoGhostAlpha : alpha * DemoGhostAlpha) : 0f;
            if (cueDemo.Group.alpha != all)
            {
                cueDemo.Group.alpha = all;
            }
            float stillAlpha = still ? 1f : 0f;
            if (demoStill.alpha != stillAlpha)
            {
                demoStill.alpha = stillAlpha;
            }
            if (!shown)
            { return; }
            if (still)
            {
                LayDemoStill(from, to);
            }
            // Standing still on the row the held portrait would cover the row's level for as long as the step lasts.
            if (demoGhost.gameObject.activeSelf == still)
            {
                demoGhost.gameObject.SetActive(!still);
            }
            Vector2 at = Vector2.LerpUnclamped(from, to, along);
            at = new Vector2(Mathf.Round(at.x), Mathf.Round(at.y));
            if (demoGhost.anchoredPosition != at)
            {
                demoGhost.anchoredPosition = at;
            }
        }
    }
}
