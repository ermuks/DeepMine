using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// What the open panels cover of the screen's left and right edge, in screen pixels, for the follow camera
    /// (storyboard S8b): the left system panel and the one sheet docked right (crew, hiring, upgrades, map, ...).
    /// The width is the panel's final one from the frame it opens, not the slide's (a width fed mid-slide restarts the
    /// camera's shift every frame). Asked only when a panel opens, closes or changes size; Sync says whether anything
    /// changed, so the camera is written to only then.
    /// </summary>
    public sealed class PanelOcclusion
    {
        public float LeftPixels { get; private set; }
        public float RightPixels { get; private set; }
        /// <summary>How often the values changed (tests: nothing is written while nothing changes).</summary>
        public int Writes { get; private set; }

        /// <summary>The system panel lies on the left screen edge, FrontEnd.SystemWidth canvas units wide.</summary>
        public static float LeftOf(bool systemOpen, float scale)
        {
            return systemOpen ? Mathf.Round(FrontEnd.SystemWidth * scale) : 0f;
        }

        /// <summary>coveredFromRight: canvas units from the right screen edge to the open sheet's left edge (0: no sheet).</summary>
        public static float RightOf(float coveredFromRight, float scale)
        {
            return coveredFromRight > 0f ? Mathf.Round(coveredFromRight * scale) : 0f;
        }

        /// <summary>True when either side is another number than at the last call.</summary>
        public bool Sync(bool systemOpen, float coveredFromRight, float scale)
        {
            float left = LeftOf(systemOpen, scale);
            float right = RightOf(coveredFromRight, scale);
            if (left == LeftPixels && right == RightPixels)
            { return false; }
            LeftPixels = left;
            RightPixels = right;
            Writes++;
            return true;
        }
    }
}
