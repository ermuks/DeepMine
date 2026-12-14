using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The crew on the map (critique round 4, S6: one texel at 60 % read as 1-2 px specks that strung into dotted
    /// lines): a 2 x 2 dot of Bone at 85 % per worker, 3 x 3 when the map is close (MapView decides). On one floor, more
    /// than six dots within 12 px of each other are one 2 px bar from the first to the last. Its own graphic over the
    /// picture, so a dot is whole pixels whatever the picture's texel; the mesh is built again only when the owner's key
    /// of the set changed (twice a second at most, twenty times while the map is dragged).
    /// </summary>
    public sealed class MapDots : MaskableGraphic
    {
        private const int BarFrom = 7;
        private const int Crowd = 12;
        private const int BarHeight = 2;
        private const int XBits = 20;
        private const long XMask = (1L << XBits) - 1L;
        private long[] keys = new long[256];
        private int count;
        private int size = 2;
        private long shownKey = long.MinValue;

        /// <summary>A new set of dots of this size (2 or 3 canvas units).</summary>
        public void Begin(int dotSize)
        {
            count = 0;
            size = dotSize;
        }

        /// <summary>A worker at (x, y) canvas units from the picture's lower left corner (both 0 or more).</summary>
        public void Add(int x, int y)
        {
            if (count == keys.Length)
            {
                // Grows with the crew, never shrinks: no allocation once the largest crew was seen.
                Array.Resize(ref keys, keys.Length * 2);
            }
            keys[count++] = ((long)y << XBits) | (uint)x;
        }

        /// <summary>key: the owner's hash of the set (positions and size); the mesh is built again only when it changed.</summary>
        public void End(long key)
        {
            if (key == shownKey)
            { return; }
            shownKey = key;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (count == 0)
            { return; }
            // Floor by floor, left to right.
            Array.Sort(keys, 0, count);
            Rect r = rectTransform.rect;
            Color32 c = color;
            int half = size / 2;
            int i = 0;
            while (i < count)
            {
                // The dots of this floor that lie within 12 px from this one: a crowd of more than six is one bar.
                long row = keys[i] >> XBits;
                long x0 = keys[i] & XMask;
                int end = i;
                while (end + 1 < count && (keys[end + 1] >> XBits) == row && (keys[end + 1] & XMask) - x0 <= Crowd)
                {
                    end++;
                }
                float y = r.yMin + row;
                if (end - i + 1 >= BarFrom)
                {
                    Quad(vh, r.xMin + x0 - half, y - BarHeight / 2, r.xMin + (keys[end] & XMask) - half + size, y - BarHeight / 2 + BarHeight, c);
                    i = end + 1;
                    continue;
                }
                // Two on the same spot are one dot (a second quad would brighten it).
                if (i == 0 || keys[i] != keys[i - 1])
                {
                    float x = r.xMin + x0 - half;
                    Quad(vh, x, y - half, x + size, y - half + size, c);
                }
                i++;
            }
        }

        private static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 c)
        {
            int v = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), c, Vector4.zero);
            vh.AddVert(new Vector3(x0, y1), c, Vector4.zero);
            vh.AddVert(new Vector3(x1, y1), c, Vector4.zero);
            vh.AddVert(new Vector3(x1, y0), c, Vector4.zero);
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v + 2, v + 3, v);
        }
    }
}
