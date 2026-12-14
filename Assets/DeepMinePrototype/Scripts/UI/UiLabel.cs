using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The interface's text: a Text whose glyphs land on whole pixels (UiSnap). The glyph bitmaps are made for the
    /// pixel grid; drawn half a pixel off they are filtered into grey two-pixel stems. The shift is applied when the
    /// mesh is built (a text or layout change, never per frame).
    /// </summary>
    public sealed class UiLabel : Text, IUiSnapped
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
            vh.PopulateUIVertex(ref v, 0);
            anchor = v.position;
            Vector2 shift;
            float scale;
            if (!UiSnap.Measure(rectTransform, anchor, out lastPixel, out shift, out scale))
            { return; }
            UiSnap.Count(shift);
            if (!UiSnap.Enabled)
            { return; }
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
    }
}
