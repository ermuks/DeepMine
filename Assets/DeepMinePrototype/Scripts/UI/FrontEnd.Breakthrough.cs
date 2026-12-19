using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // The rhythm comes from the actual deepest cut, never a timer that
        // advances the terrain. The burst plays in UI time even at 10x.
        private int rushRun = -1, rushMark = -1;
        private float rushAge, rushLife;
        private float shardAge;
        private int lastBurstStep;
        private bool bigBurst;
        private RectTransform rushTag, rushDust;
        private CanvasGroup rushAlpha;
        private Text rushText;
        private Image rushIcon;
        private readonly RectTransform[] rushChips = new RectTransform[24];
        private Vector2 rushOrigin;

        private void BuildRushFx()
        {
            rushTag = UiKit.Rect("DeepRush", stripRoot);
            UiKit.Place(rushTag, new Vector2(.5f,0), new Vector2(.5f,0), new Vector2(.5f,1),
                new Vector2(0,-10), new Vector2(380,48));
            rushAlpha = rushTag.gameObject.AddComponent<CanvasGroup>();
            rushAlpha.blocksRaycasts = false;
            MineArt.ShiftPlate(rushTag, true);
            rushIcon = UiKit.Icon(rushTag, UiKit.Ic("pickaxe"), 26, Color.white);
            UiKit.Center(rushIcon.rectTransform, -151, 0, 26, 26);
            rushText = UiKit.Line(rushTag, "", Theme.F18, Theme.Amber, TextAnchor.MiddleCenter);
            UiKit.Stretch(rushText.rectTransform, 50, 15, 4, 4);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int j = 0; j < 3; ++j)
                {
                    var rail = UiKit.Flat("Strike", rushTag, j == 1 ? Theme.Amber : Theme.Bone);
                    int length = j == 1 ? 34 : 16;
                    UiKit.Center(rail.rectTransform, side * (194 + length * .5f), (j - 1) * 6, length, 2);
                }
            }
            rushDust = UiKit.Rect("DeepRushChips", stripRoot);
            UiKit.Center(rushDust, 0, 0, 0, 0);
            rushDust.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            for (int i = 0; i < rushChips.Length; i++)
            {
                var chip = UiKit.Flat("Shard", rushDust, i % 3 == 0 ? Theme.Amber : i % 3 == 1 ? Theme.Bone : Theme.Positive);
                rushChips[i] = chip.rectTransform;
                UiKit.Center(rushChips[i], 0, 0, 6, 6);
            }
            rushTag.gameObject.SetActive(false);
            rushDust.gameObject.SetActive(false);
        }

        private void TickRushFx(float dt)
        {
            if (w.StageGoalDepth < GameWorld.BreakthroughDepth || w.OilPipeInstalled)
            {
                if (rushTag != null && rushTag.gameObject.activeSelf) rushTag.gameObject.SetActive(false);
                if (rushDust != null && rushDust.gameObject.activeSelf) rushDust.gameObject.SetActive(false);
                return;
            }
            int mark = (int)Math.Floor(w.StageDeepMeters / 25.0);
            int step = (int)Math.Floor(w.StageDeepMeters / 5.0);
            bool start = w.StageRuns != rushRun;
            if (start)
            {
                rushRun = w.StageRuns;
                rushMark = mark;
                lastBurstStep = step;
                rushLife = 0;
                shardAge = 1;
            }
            bool crossing = mark > rushMark && mark * 25 >= GameWorld.BreakthroughDepth;
            if (crossing || (start && w.RushTier > 0))
            {
                if (rushTag == null) BuildRushFx();
                bool rushMajor = crossing && mark % 4 == 0;
                rushAge = 0;
                rushLife = rushMajor ? 2.2f : start ? 1.65f : .92f;
                rushText.color = rushMajor ? Theme.Positive : Theme.Amber;
                rushIcon.sprite = UiKit.Ic(rushMajor ? "check" : "pickaxe");
                string factor = w.RushRate.ToString("0.#", CultureInfo.InvariantCulture);
                rushText.text = w.ContinuousMining && rushMajor
                    ? (w.OilFieldReached ? loc.T("stage.oil_found") :
                        loc.F("rush.next", mark * 25, (int)w.StageGoalDepth))
                    : rushMajor ? (w.FinalStage ? loc.T("stage.oil_found") :
                    loc.F("rush.open", mark * 25, (int)w.StageDepthOf(w.StageNumber + 1))) :
                    loc.F("rush.speed", mark * 25, factor);
            }
            rushMark = mark;
            if (rushTag == null) return;
            // Anchor shattering rock at actual new depth, throttled in real time.
            // Off-screen cuts only celebrate milestones beside the depth gauge.
            if (!DeviceSettings.ReduceMotion && (crossing || (step > lastBurstStep && shardAge > .55f)))
            {
                Vector2 hit = hud.WorldToCanvas(w.StageDeepCellX * WorldConstants.CellSize, -w.StageDeepMeters);
                Vector2 size = hud.LogicalSize;
                bool visible = hit.x >= 60 && hit.x <= size.x - 60 && hit.y >= 60 && hit.y <= size.y - 180;
                if (visible || crossing)
                {
                    rushOrigin = visible ? hit - new Vector2(size.x * .5f + stripRoot.anchoredPosition.x,
                        size.y - Theme.Edge - StripHeight * .5f) : new Vector2(0, -88);
                    bigBurst = crossing;
                    shardAge = 0;
                }
            }
            lastBurstStep = step;
            if (!host.IsPaused) { rushAge += dt; shardAge += dt; }
            bool show = rushAge < rushLife && !RelicBookOpen && !w.ReturningToPost;
            if (rushTag.gameObject.activeSelf != show) rushTag.gameObject.SetActive(show);
            bool dust = shardAge < .68f && !DeviceSettings.ReduceMotion && !RelicBookOpen;
            if (rushDust.gameObject.activeSelf != dust) rushDust.gameObject.SetActive(dust);
            if (show) rushAlpha.alpha = Mathf.Clamp01((rushLife - rushAge) * 5);
            if (!dust) return;
            float t = shardAge / .68f;
            for (int i = 0; i < rushChips.Length; ++i)
            {
                float sign = (i & 1) == 0 ? 1 : -1;
                float width = 55 + i * 47 % 140;
                float rise = 60 + i * 79 % 245;
                float scale = bigBurst ? 1.35f : .62f;
                var chip = rushChips[i];
                chip.anchoredPosition = rushOrigin + new Vector2(sign * (12 + width * t), rise * t - 265 * t * t) * scale;
                chip.localScale = Vector3.one * ((1 - t*t) * scale * (1 + i % 3 * .33f));
            }
        }
    }
}
