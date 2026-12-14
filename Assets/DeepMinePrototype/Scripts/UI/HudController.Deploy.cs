using UnityEngine;

namespace DeepMine
{
    /// <summary>What the crew drag (DragDeploy, WP7c) needs from the HUD: a layer above the sheet and the world-to-canvas point.</summary>
    public sealed partial class HudController
    {
        private RectTransform deployLayer;

        /// <summary>Above every HUD layer and under the tooltip; made the first time the crew sheet is built.</summary>
        public RectTransform DeployLayer
        {
            get
            {
                if (deployLayer == null)
                {
                    deployLayer = UiKit.Rect("Deploy", root);
                    UiKit.Stretch(deployLayer, 0, 0, 0, 0);
                    // Its pieces follow the pointer every frame: they re-batch only themselves.
                    UiKit.OwnCanvas(deployLayer, true);
                    // The tooltip stays the last child.
                    deployLayer.SetSiblingIndex(Mathf.Max(0, root.childCount - 2));
                }
                return deployLayer;
            }
        }

        /// <summary>Canvas units from the bottom left for a place in the mine (the same pixel snapping as the world labels).</summary>
        public Vector2 DeployWorldToCanvas(double x, double y)
        {
            return WorldToCanvas(x, y);
        }
    }
}
