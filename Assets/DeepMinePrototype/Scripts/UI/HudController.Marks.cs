using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Who is who, said in the world layer (critique round 3): the "나" plate over my miner while the game is young and
    /// someone stands near him (B1).
    /// </summary>
    public sealed partial class HudController
    {
        /// <summary>The plate shows during the first ten minutes of play (game seconds) ...</summary>
        private const double MePlateSeconds = 600.0;
        /// <summary>... whenever a worker is this close to my miner (metres).</summary>
        private const double MePlateNear = 3.0;
        /// <summary>From the helmet to the plate's foot: the diamond's 6 px gap, its 12 px and edge, 4 px of air (screen pixels).</summary>
        private const float MePlateLift = 6f + 13f + 4f;

        private RectTransform mePlate;
        private CanvasGroup mePlateGroup;
        private bool mePlateShown;
        private bool mePlateNear;
        private readonly List<WorkerAgent> nearScratch = new List<WorkerAgent>();

        private void BuildMarks()
        {
            // B1: the building plate's style, one word.
            mePlate = UiKit.Rect("MePlate", worldLayer);
            mePlateGroup = mePlate.gameObject.AddComponent<CanvasGroup>();
            mePlateGroup.blocksRaycasts = false;
            mePlateGroup.interactable = false;
            mePlateGroup.alpha = 0f;
            Image plate = UiKit.Control("Plate", mePlate, Theme.Ink800);
            plate.raycastTarget = false;
            UiKit.Stretch(plate.rectTransform, 0, 0, 0, 0);
            UiKit.Outline(plate.transform, 8).color = MarkerEdge;
            Text word = UiKit.Lift(UiKit.Bold(plate.transform, loc.T("hud.me"), Theme.F13, Theme.Bone, TextAnchor.MiddleCenter));
            word.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(word.rectTransform, 0, 0, 0, 0);
            float width = TextWidth(word) + 2f * Theme.S8;
            width += width % 2f;
            UiKit.Place(mePlate, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(width, MarkerPlateHeight));
            mePlate.gameObject.SetActive(false);
        }

        /// <summary>Every frame while the world layer is up.</summary>
        private void UpdateMarks()
        {
            UpdateMePlate();
        }

        /// <summary>
        /// "나" over the diamond (B1): during the first ten minutes of play, whenever a worker is within 3 m of my miner
        /// (looked at ten times a second through the crew's spatial hash), and not when zoomed far out.
        /// </summary>
        private void UpdateMePlate()
        {
            PlayerAgent p = w.Player;
            bool young = w.Clock.SimTime < MePlateSeconds && w.Crew.Count > 0;
            if (slowFrame)
            {
                mePlateNear = false;
                if (young)
                {
                    nearScratch.Clear();
                    w.Crew.QueryNear(p.Motor.X, p.Motor.Y, MePlateNear, nearScratch);
                    mePlateNear = nearScratch.Count > 0;
                    nearScratch.Clear();
                }
            }
            bool want = young && mePlateNear && chromeVisible && p.Visible && host.CameraCtl.PixelsPerCell >= MarkersBelowPixelsPerCell;
            if (want)
            {
                float unit = 1f / Mathf.Max(0.01f, canvas.scaleFactor);
                Vector2 at = WorldToCanvas(p.Motor.X, p.Motor.Y + w.Defs.Balance.agentHeightMeters * HelmetTop);
                // Whole screen pixels, not whole canvas units (WP-PX handoff): at a canvas scale of 0.67 or 1.33 rounding in
                // canvas units moved the plate against the miner it names.
                at = new Vector2(Mathf.Round(at.x / unit) * unit, Mathf.Round(at.y / unit + MePlateLift) * unit);
                if (mePlate.anchoredPosition != at)
                {
                    mePlate.anchoredPosition = at;
                }
            }
            if (want == mePlateShown)
            { return; }
            mePlateShown = want;
            if (want)
            {
                mePlate.gameObject.SetActive(true);
            }
            UiMotion.Alpha(mePlateGroup, want ? 1f : 0f, MarkerFade, want ? Ease.OutCubic : Ease.InCubic);
        }
    }
}
