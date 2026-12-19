using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>One mine track per skill link. A secondary requirement uses only the dotted survey line.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SkillRail : MaskableGraphic
    {
        private static readonly Color32 Outline = MineArt.Paint(0x0c1118);
        private Vector2 start, direction, across;
        private float length, visible;
        private bool prerequisite, bought, locked;
        public float Progress => length > 0f ? visible / length : 0f;

        public static SkillRail Create(RectTransform parent, Vector2 from, Vector2 to, bool prerequisite)
        {
            RectTransform rt = UiKit.Rect(prerequisite ? "Requirement" : "Rail", parent);
            Vector2 centre = (from + to) * .5f;
            Vector2 delta = to - from;
            // Include the ends of the ties in the culling rectangle, even for an axis-aligned track.
            UiKit.Center(rt, centre.x, centre.y, Mathf.Abs(delta.x) + 28f, Mathf.Abs(delta.y) + 28f);
            SkillRail rail = rt.gameObject.AddComponent<SkillRail>();
            rail.raycastTarget = false;
            rail.prerequisite = prerequisite;
            rail.start = from - centre;
            rail.length = rail.visible = delta.magnitude;
            rail.direction = delta.normalized;
            rail.across = new Vector2(-rail.direction.y, rail.direction.x);
            // Light the upper or left rail regardless of which node is the parent.
            if (rail.across.y < rail.across.x) rail.across = -rail.across;
            return rail;
        }

        public void State(bool bought, bool locked)
        {
            if (this.bought == bought && this.locked == locked) return;
            this.bought = bought;
            this.locked = locked;
            SetVerticesDirty();
        }

        public void Grow(float share)
        {
            float next = length * Mathf.Clamp01(share);
            if (visible == next) return;
            visible = next;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (visible < 1f) return;
            Vector2 end = start + direction * visible;
            if (prerequisite)
            {
                Color32 ink = MineArt.Paint(locked ? 0x69747e : bought ? 0xb39369 : 0x969a9b);
                for (float t = 0; t < visible; t += 18f)
                {
                    Vector2 a = start + direction * t;
                    Vector2 b = start + direction * Mathf.Min(t + 9f, visible);
                    Stroke(vh, a, b, 4, ink);
                }
                return;
            }

            Color32 timber = MineArt.Paint(locked ? 0x48535f : bought ? 0xa26b45 : 0x795945);
            Color32 light = MineArt.Paint(locked ? 0x737f8b : bought ? 0xe8b76e : 0xb7aca0);
            Color32 shade = MineArt.Paint(locked ? 0x596674 : bought ? 0xc38a4d : 0x92887e);
            Stroke(vh, start, end, 16, Outline);
            for (float t = 10f; t <= visible; t += 20f)
            {
                Vector2 p = start + direction * t;
                Stroke(vh, p - across * 11f, p + across * 11f, 10, Outline);
                Stroke(vh, p - across * 9f, p + across * 9f, 6, timber);
            }
            Vector2 offset = across * 5.5f;
            Stroke(vh, start + offset, end + offset, 6, Outline);
            Stroke(vh, start - offset, end - offset, 6, Outline);
            Stroke(vh, start + offset, end + offset, 4, light);
            Stroke(vh, start - offset, end - offset, 4, shade);
        }

        // March along the longer axis. Two-unit steps overlap across the width of
        // even the thinnest diagonal. Horizontal and vertical strokes take one quad.
        private static void Stroke(VertexHelper vh, Vector2 a, Vector2 b, int width, Color32 ink)
        {
            bool vertical = Mathf.Abs(b.y - a.y) > Mathf.Abs(b.x - a.x);
            if (vertical)
            {
                a = new Vector2(a.y, a.x);
                b = new Vector2(b.y, b.x);
            }
            if (b.x < a.x) { Vector2 swap = a; a = b; b = swap; }
            int x = Mathf.RoundToInt(a.x), stop = Mathf.RoundToInt(b.x);
            if (x >= stop) return;
            float slope = (b.y - a.y) / (b.x - a.x);
            int span = Mathf.RoundToInt(width * Mathf.Sqrt(1f + slope * slope));
            while (x < stop)
            {
                int next = slope == 0f ? stop : Mathf.Min(x + 2, stop);
                float mid = a.y + ((x + next) * .5f - a.x) * slope;
                int y = Mathf.FloorToInt(mid - .5f * span + .5f);
                if (vertical) Quad(vh, y, x, y + span, next, ink);
                else Quad(vh, x, y, next, y + span, ink);
                x = next;
            }
        }

        private static void Quad(VertexHelper vh, int x, int y, int right, int top, Color32 ink)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x, y), ink, Vector4.zero);
            vh.AddVert(new Vector3(x, top), ink, Vector4.zero);
            vh.AddVert(new Vector3(right, top), ink, Vector4.zero);
            vh.AddVert(new Vector3(right, y), ink, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
