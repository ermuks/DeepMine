using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>A graphic whose mesh is moved onto the pixel grid when it is built (UiLabel, UiIcon).</summary>
    public interface IUiSnapped
    {
        int SnapIndex { get; set; }

        /// <summary>Asks for a new mesh when the graphic has come to rest on another fraction of a pixel than it was built for.</summary>
        void SnapCheck();
    }

    /// <summary>
    /// Whole-pixel placement for text and icons. A label centred in a box of odd width, or in a row a layout group
    /// centred, starts on a half pixel: the bilinear filter then spreads every 1 px stem over two pixels at half
    /// strength, which reads as blur. The mesh is moved by that fraction when it is built, measured against the HUD
    /// canvas (so a parent that itself sits on a half pixel is covered). What moved since (a sheet that slid in, a
    /// layout that re-centred a row) is found by Tick: a few graphics per frame, and only one that has stopped
    /// moving is rebuilt, so nothing is rebuilt during an animation. -dmUiSoft switches it off (before/after pictures).
    /// </summary>
    public static class UiSnap
    {
        public static bool Enabled = true;
        private const int PerFrame = 96;
        private static readonly List<IUiSnapped> items = new List<IUiSnapped>(2048);
        private static RectTransform root;
        private static Canvas rootCanvas;
        private static int cursor;
        /// <summary>Meshes built since the start, and how many of them were more than a tenth of a pixel off the grid (the evidence).</summary>
        public static int Built;
        public static int OffGrid;

        public static void SetRoot(Canvas canvas)
        {
            rootCanvas = canvas;
            root = canvas != null ? (RectTransform)canvas.transform : null;
        }

        public static void Add(IUiSnapped s)
        {
            s.SnapIndex = items.Count;
            items.Add(s);
        }

        public static void Remove(IUiSnapped s)
        {
            int i = s.SnapIndex;
            if (i < 0 || i >= items.Count || items[i] != s)
            { return; }
            int last = items.Count - 1;
            IUiSnapped moved = items[last];
            items[i] = moved;
            moved.SnapIndex = i;
            items.RemoveAt(last);
            s.SnapIndex = -1;
        }

        /// <summary>
        /// Where the local point of rt lands on screen, in pixels from the canvas corner, and how far (in pixels) it has
        /// to move to be on a whole one. False when there is no HUD canvas to measure against.
        /// </summary>
        public static bool Measure(RectTransform rt, Vector2 local, out Vector2 pixel, out Vector2 shift, out float scale)
        {
            pixel = Vector2.zero;
            shift = Vector2.zero;
            scale = 1f;
            if (root == null)
            { return false; }
            scale = rootCanvas.scaleFactor;
            if (scale <= 0f)
            { return false; }
            Vector3 c = root.InverseTransformPoint(rt.TransformPoint(local));
            Rect r = root.rect;
            pixel = new Vector2((c.x - r.xMin) * scale, (c.y - r.yMin) * scale);
            // A point exactly between two pixels always goes the same way, whatever the rounding noise: labels of one row
            // must not part by a pixel.
            shift = new Vector2(Mathf.Floor(pixel.x + 0.49f) - pixel.x, Mathf.Floor(pixel.y + 0.49f) - pixel.y);
            return true;
        }

        /// <summary>True when two shifts put the mesh on different fractions of a pixel (a whole pixel apart is the same).</summary>
        public static bool Differs(Vector2 a, Vector2 b)
        {
            float dx = a.x - b.x;
            float dy = a.y - b.y;
            dx -= Mathf.Round(dx);
            dy -= Mathf.Round(dy);
            return Mathf.Abs(dx) > 0.02f || Mathf.Abs(dy) > 0.02f;
        }

        /// <summary>Counts one built mesh for the evidence numbers.</summary>
        public static void Count(Vector2 shift)
        {
            Built++;
            if (Mathf.Abs(shift.x) > 0.1f || Mathf.Abs(shift.y) > 0.1f)
            {
                OffGrid++;
            }
        }

        public static void Tick()
        {
            int count = items.Count;
            if (!Enabled || count == 0)
            { return; }
            int n = count < PerFrame ? count : PerFrame;
            for (int i = 0; i < n; i++)
            {
                if (cursor >= items.Count)
                {
                    cursor = 0;
                }
                items[cursor].SnapCheck();
                cursor++;
            }
        }
    }
}
