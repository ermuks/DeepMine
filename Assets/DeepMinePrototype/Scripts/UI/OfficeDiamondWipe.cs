using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class OfficeDiamondWipe : MaskableGraphic
    {
        // The caller drives 0 -> 1, holds, then drives 1 -> 0. Both passes
        // visit the same geometry, independent of frame rate and game speed.
        private float cover;
        private static readonly Color32 Ink = new Color32(0, 0, 0, 255);

        internal void SetCover(float amount)
        {
            float next = Mathf.Clamp01(amount);
            if (next == cover) return;
            cover = next;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = rectTransform.rect;
            if (r.width <= 0 || r.height <= 0) return;
            if (cover == 0 || cover == 1)
            {
                // Preserve the full-screen input surface while the caller keeps
                // this object active. The black hold is one uninterrupted quad.
                Fill(mesh, r, r.width, cover == 1 ? Ink : new Color32(0, 0, 0, 0));
                return;
            }

            // Stagger the centres by half a row. Every dx by dy cell has
            // diamonds on opposite corners, so half the sum of the pitches
            // reaches every point in it. The extra unit overlaps shared edges.
            float scale = Mathf.Max(1f, Mathf.Max(r.width / 3840f, r.height / 2160f));
            float dx = 60 * scale, dy = 44 * scale;
            float radius = (dx + dy) * .5f + scale;
            const float slope = .11f;
            float growth = 9 * dx;
            float front = cover * (r.width + radius + slope * (r.height + radius) + growth);

            // Replace the completed part of the wave with a solid strip.
            // Only generate diamonds near the leading edge, including centres
            // just beyond the screen that cover the final corners.
            float done = front - growth - slope * (r.height + radius) - radius;
            if (done > 0) Fill(mesh, r, done, Ink);
            int first = Mathf.Max(0, Mathf.FloorToInt((done - radius) / dx));
            for (int col = first; col * dx <= r.width + radius; ++col)
            {
                float x = col * dx;
                if (x - slope * radius >= front) break;
                for (float y = -(col & 1) * dy; y <= r.height + radius; y += 2 * dy)
                {
                    float t = (front - x - slope * y) / growth;
                    if (t <= 0) break;
                    float s = Mathf.Min(t, 1) * radius;
                    float cx = r.xMin + x, cy = r.yMax - y;
                    Quad(mesh, new Vector2(cx - s, cy), new Vector2(cx, cy + s),
                        new Vector2(cx + s, cy), new Vector2(cx, cy - s), Ink);
                }
            }
        }

        private static void Fill(VertexHelper mesh, Rect r, float width, Color32 ink)
        {
            float end = r.xMin + width;
            Quad(mesh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax),
                new Vector2(end, r.yMax), new Vector2(end, r.yMin), ink);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 ink)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(a, ink, Vector2.zero);
            mesh.AddVert(b, ink, Vector2.zero);
            mesh.AddVert(c, ink, Vector2.zero);
            mesh.AddVert(d, ink, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
