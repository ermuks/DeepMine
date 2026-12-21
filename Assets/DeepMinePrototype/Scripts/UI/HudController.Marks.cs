using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Locate the owner on arrival and in crowds, or identify the worker being followed.
    /// </summary>
    public sealed partial class HudController
    {
        private const float JoinMarkerSeconds = 2.5f;
        private const double MePlateNear = 3.0;
        /// <summary>From the helmet to the plate's foot: the diamond's 6 px gap, its 12 px and edge, 4 px of air (screen pixels).</summary>
        private const float MePlateLift = 6f + 13f + 4f;
        private const float WatchPlateLift = 6f; // A worker has no diamond between helmet and eye.

        private RectTransform mePlate;
        private CanvasGroup mePlateGroup;
        private Text identityWord;
        private Image watchEye;
        private bool mePlateShown;
        private bool mePlateNear;
        private bool ownerInField;
        private float joinMarkerUntil;
        private readonly List<WorkerAgent> nearScratch = new List<WorkerAgent>();

        private void BuildMarks()
        {
            // B1: the building plate's style, one word.
            mePlate = UiKit.Rect("MePlate", worldLayer);
            mePlateGroup = mePlate.gameObject.AddComponent<CanvasGroup>();
            mePlateGroup.blocksRaycasts = false;
            mePlateGroup.interactable = false;
            mePlateGroup.alpha = 0f;
            Image plate = MakeMarkerPlate(mePlate);
            UiKit.Stretch(plate.rectTransform, 0, 0, 0, 0);
            Text word = identityWord = UiKit.Lift(UiKit.Bold(plate.transform, loc.T("hud.me"), Theme.F15, Theme.Bone, TextAnchor.MiddleCenter));
            word.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(word.rectTransform, 0, 0, 0, 0);
            watchEye = UiKit.Icon(plate.transform, UiKit.Ic("observe"), 24, Color.white);
            UiKit.Center(watchEye.rectTransform, 0, 0, 24, 24);
            watchEye.enabled = false;
            float width = Mathf.Max(40f, TextWidth(word) + 2f * Theme.S8);
            width += width % 2f;
            UiKit.Place(mePlate, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(width, MarkerPlateHeight));
            mePlate.gameObject.SetActive(false);
        }

        /// <summary>Every frame while the world layer is up.</summary>
        private void UpdateMarks()
        {
            UpdateMePlate();
        }

        private void UpdateMePlate()
        {
            PlayerAgent p = w.Player;
            bool field = !w.StageRules || w.StagePhase == StagePhase.Running;
            bool joined = field && !w.DispatchOnly && !p.StageOut && !p.StageHidden;
            if (joined && !ownerInField) joinMarkerUntil = UiTime.Now + JoinMarkerSeconds;
            ownerInField = joined;
            bool closeView = field && chromeVisible && host.CameraCtl.PixelsPerCell >= MarkersBelowPixelsPerCell;
            if (!joined || !closeView || !p.Visible) mePlateNear = false;
            else if (slowFrame)
            {
                nearScratch.Clear();
                w.Crew.QueryNear(p.Motor.X, p.Motor.Y, MePlateNear, nearScratch);
                mePlateNear = false;
                foreach (var worker in nearScratch)
                {
                    if (worker.StageOut || worker.StageHidden || worker.Dismissing) continue;
                    mePlateNear = true;
                    break;
                }
                nearScratch.Clear();
            }
            // Only an explicitly tracked worker gets the eye. Free observation has no
            // selected actor. Reuse the plate's existing exclusion space for floating loot.
            var watched = w.DispatchOnly ? host.CameraCtl.ObservedWorker : null;
            bool tracking = watched != null && !watched.StageHidden && !watched.StageOut && watched.Visible;
            bool showOwner = joined && p.Visible && (UiTime.Now < joinMarkerUntil || mePlateNear);
            bool want = closeView && (tracking || showOwner);
            if (want)
            {
                if (watchEye.enabled != tracking)
                {
                    watchEye.enabled = tracking;
                    identityWord.enabled = !tracking;
                }
                var motor = tracking ? watched.Motor : p.Motor;
                float unit = 1f / Mathf.Max(0.01f, canvas.scaleFactor);
                float lift = tracking ? WatchPlateLift : MePlateLift;
                double height = w.Defs.Balance.agentHeightMeters * HelmetTop * (tracking ? CharacterViewManager.WorkerScale : 1f);
                Vector2 at = WorldToCanvas(motor.X, motor.Y + height);
                // Whole screen pixels, not whole canvas units (WP-PX handoff): at a canvas scale of 0.67 or 1.33 rounding in
                // canvas units moved the plate against the miner it names.
                at = new Vector2(Mathf.Round(at.x / unit) * unit, Mathf.Round(at.y / unit + lift) * unit);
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
