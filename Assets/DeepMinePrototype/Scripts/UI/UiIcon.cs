using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// An icon image that lands on whole pixels. The icon set is drawn natively at 16, 20 and 24 px and shown 1:1
    /// (UiKit.Ic(name, px)); a layout group that centres it in an odd space puts it on a half pixel, where the
    /// filtering smears every edge over two pixels. When the mesh is built (on a sprite, size or layout change, never
    /// per frame) the quad is moved by the fraction that puts its corner on the pixel grid of the HUD canvas (UiSnap:
    /// a parent that sits on a half pixel itself is covered, and what came to rest elsewhere is built again).
    /// </summary>
    public sealed class UiIcon : Image, ILayoutSelfController, IUiSnapped
    {
        private Vector2 anchor;
        private Vector2 appliedShift;
        private Vector2 lastPixel;
        private bool hasAnchor;

        public int SnapIndex { get; set; }

        protected override void OnEnable()
        {
            base.OnEnable();
            UiSnap.Add(this);
        }

        protected override void OnDisable()
        {
            UiSnap.Remove(this);
            base.OnDisable();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            base.OnPopulateMesh(vh);
            hasAnchor = false;
            int count = vh.currentVertCount;
            if (count == 0)
            { return; }
            UIVertex v = default(UIVertex);
            // Painted sprites carry their own palette. Keep fades and the disabled state.
            if (MineIcons.IsPixel(sprite))
            {
                for (int i = 0; i < count; i++)
                {
                    vh.PopulateUIVertex(ref v, i);
                    v.color = new Color32(255, 255, 255, v.color.a);
                    vh.SetUIVertex(v, i);
                }
            }
            vh.PopulateUIVertex(ref v, 0);
            anchor = v.position;
            Vector2 shift;
            float scale;
            if (!UiSnap.Measure(rectTransform, anchor, out lastPixel, out shift, out scale) || !UiSnap.Enabled)
            {
                SnapToParent(vh, count);
                return;
            }
            hasAnchor = true;
            appliedShift = shift;
            if (Mathf.Abs(shift.x) < 0.002f && Mathf.Abs(shift.y) < 0.002f)
            { return; }
            float dx = shift.x / scale;
            float dy = shift.y / scale;
            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.position.x += dx;
                v.position.y += dy;
                vh.SetUIVertex(v, i);
            }
        }

        /// <summary>The older rule (-dmUiSoft, or no HUD canvas): the corner on a whole pixel of the parent's rect.</summary>
        private void SnapToParent(VertexHelper vh, int count)
        {
            RectTransform rt = rectTransform;
            RectTransform parent = rt.parent as RectTransform;
            Canvas c = canvas;
            if (parent == null || c == null)
            { return; }
            float scale = c.rootCanvas.scaleFactor;
            if (scale <= 0f)
            { return; }
            Vector2 corner = (Vector2)rt.localPosition + rt.rect.min - parent.rect.min;
            float dx = Mathf.Round(corner.x * scale) / scale - corner.x;
            float dy = Mathf.Round(corner.y * scale) / scale - corner.y;
            if (Mathf.Abs(dx) < 0.001f && Mathf.Abs(dy) < 0.001f)
            { return; }
            UIVertex v = default(UIVertex);
            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.position.x += dx;
                v.position.y += dy;
                vh.SetUIVertex(v, i);
            }
        }

        public void SnapCheck()
        {
            if (!hasAnchor)
            { return; }
            Vector2 pixel;
            Vector2 shift;
            float scale;
            if (!UiSnap.Measure(rectTransform, anchor, out pixel, out shift, out scale))
            { return; }
            bool still = (pixel - lastPixel).sqrMagnitude < 0.0001f;
            lastPixel = pixel;
            if (still && UiSnap.Differs(shift, appliedShift))
            {
                SetVerticesDirty();
            }
        }

        // A layout group placed it anew (a label beside it changed width): the snap is measured again.
        public void SetLayoutHorizontal()
        {
            SetVerticesDirty();
        }

        public void SetLayoutVertical()
        {
        }
    }
}
