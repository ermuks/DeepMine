using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // One silhouette for the profile button, roster and mining HUD. The
    // hollow / solid sign remains readable without relying on colour.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class WorkerStar : MaskableGraphic
    {
        private static readonly string[] Stamp =
        {
            ".......#.......",
            "......###......",
            "......#+#......",
            ".....##+##.....",
            ".....#+++#.....",
            "######+++######",
            ".##+++++++++##.",
            "..##+++++++##..",
            "...##+++++##...",
            "....#+++++#....",
            "...##++#++##...",
            "...#++###++#...",
            "..##+##.##+##..",
            "..####...####..",
            "..##.......##.."
        };

        private bool filled = true;
        internal bool Filled
        {
            get => filled;
            set
            {
                if (filled == value) return;
                filled = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = rectTransform.rect;
            float unit = Mathf.Min(r.width, r.height) / Stamp.Length;
            Vector2 top = r.center + new Vector2(-1f, 1f) * (unit * Stamp.Length * .5f);
            Color32 tint = color;
            for (int row = 0; row < Stamp.Length; row++)
            {
                string line = Stamp[row];
                float y = top.y - row * unit;
                int start = -1;
                for (int x = 0; x <= line.Length; x++)
                {
                    if (x < line.Length && (line[x] == '#' || (filled && line[x] == '+')))
                    {
                        if (start == -1) start = x;
                        continue;
                    }
                    if (start == -1) continue;
                    float left = top.x + start * unit, right = top.x + x * unit;
                    int i = mesh.currentVertCount;
                    mesh.AddVert(new Vector3(left, y), tint, Vector2.zero);
                    mesh.AddVert(new Vector3(right, y), tint, Vector2.zero);
                    mesh.AddVert(new Vector3(right, y - unit), tint, Vector2.zero);
                    mesh.AddVert(new Vector3(left, y - unit), tint, Vector2.zero);
                    mesh.AddTriangle(i, i + 1, i + 2);
                    mesh.AddTriangle(i, i + 2, i + 3);
                    start = -1;
                }
            }
        }
    }
}
