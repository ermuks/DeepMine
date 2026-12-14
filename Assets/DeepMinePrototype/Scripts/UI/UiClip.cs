using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// A RectMask2D that clips what is drawn but never refuses a click: a control that rides a moving edge (the tool
    /// dock's, critique round 4, H6) takes its clicks from the first frame even where the edge has not reached it yet.
    /// </summary>
    public sealed class UiClip : RectMask2D
    {
        public override bool IsRaycastLocationValid(Vector2 sp, Camera eventCamera)
        {
            return true;
        }
    }
}
