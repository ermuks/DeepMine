using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// A 1 px dark outline on all eight neighbours (critique round 3, C2: the one-pixel shadow under world numbers was
    /// lost over light rock). Eight copies of the glyphs in EffectColor under the original, moved by one canvas unit;
    /// built only when the mesh is (a new text), never per frame, so moving or fading the label costs nothing extra.
    /// </summary>
    public sealed class UiOutline8 : BaseMeshEffect
    {
        public Color EffectColor = new Color32(0x0E, 0x12, 0x18, 0xFF);
        private static readonly List<UIVertex> verts = new List<UIVertex>();
        private static readonly Vector2[] offsets =
        {
            new Vector2(-1f, -1f), new Vector2(0f, -1f), new Vector2(1f, -1f), new Vector2(-1f, 0f),
            new Vector2(1f, 0f), new Vector2(-1f, 1f), new Vector2(0f, 1f), new Vector2(1f, 1f)
        };

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive())
            { return; }
            verts.Clear();
            vh.GetUIVertexStream(verts);
            int n = verts.Count;
            if (n == 0)
            { return; }
            int total = n * (offsets.Length + 1);
            if (verts.Capacity < total)
            {
                verts.Capacity = total;
            }
            for (int k = 0; k < offsets.Length; k++)
            {
                for (int i = 0; i < n; i++)
                {
                    UIVertex v = verts[i];
                    v.position.x += offsets[k].x;
                    v.position.y += offsets[k].y;
                    Color32 c = EffectColor;
                    c.a = (byte)(c.a * v.color.a / 255);
                    v.color = c;
                    verts.Add(v);
                }
            }
            // The original glyphs last, on top: move them to the end of the stream.
            for (int i = 0; i < n; i++)
            {
                verts.Add(verts[i]);
            }
            verts.RemoveRange(0, n);
            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
            verts.Clear();
        }
    }
}
