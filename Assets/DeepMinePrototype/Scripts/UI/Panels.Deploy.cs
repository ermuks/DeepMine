using UnityEngine;

namespace DeepMine
{
    /// <summary>The sheet's part in a crew drag (DragDeploy, WP7c): it gets out of the way without closing.</summary>
    public sealed partial class PanelManager
    {
        private CanvasGroup deployHeader;

        /// <summary>
        /// on: the frame at 20 %, words and icons gone, no clicks taken, so the mine under the sheet can be seen and
        /// dropped on. off: as it was. The view inside is untouched (the list keeps its place).
        /// </summary>
        public float ProbeSheetBodyAlpha
        {
            get { return sheet != null && sheet.BodyGroup != null ? sheet.BodyGroup.alpha : -1f; }
        }

        public void DeployFade(bool on, float seconds)
        {
            if (sheet == null)
            { return; }
            if (deployHeader == null)
            {
                deployHeader = sheet.Header.GetComponent<CanvasGroup>();
                if (deployHeader == null)
                {
                    deployHeader = sheet.Header.gameObject.AddComponent<CanvasGroup>();
                }
            }
            bool shown = open != PanelId.None && sheet.IsOpen;
            if (!shown)
            {
                // Closed meanwhile: only the parts this fade owns go back; the sheet's own alpha is its close animation's.
                // Through UiMotion, at once: a fade still running would otherwise end at 0 after this (code review M2).
                UiMotion.Alpha(sheet.BodyGroup, 1f, 0f);
                UiMotion.Alpha(deployHeader, 1f, 0f);
                return;
            }
            sheet.Group.blocksRaycasts = !on;
            UiMotion.Alpha(sheet.Group, on ? 0.2f : 1f, seconds, Ease.OutCubic);
            UiMotion.Alpha(sheet.BodyGroup, on ? 0f : 1f, seconds, Ease.OutCubic);
            UiMotion.Alpha(deployHeader, on ? 0f : 1f, seconds, Ease.OutCubic);
        }

        /// <summary>The upgrade ladder's tile (S5 4): the crew list, sorted by what is left to that ore's level.</summary>
        private bool ShowCrewTowardTier(int tier)
        {
            Show(PanelId.Crew);
            if (open != PanelId.Crew || crewList == null)
            {
                // Nobody hired yet: the rail's small panel answered instead of the list.
                return false;
            }
            crewList.SortTowardTier(tier);
            return true;
        }

        /// <summary>The sheet's frame in the drag layer's units: leaving it turns the drag into a drop on the world.</summary>
        public Rect DeploySheetRect(DragDeploy drag)
        {
            return drag.CanvasRect(sheet.Frame);
        }
    }
}
