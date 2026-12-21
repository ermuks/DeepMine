using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // Same 24-sample time window and price scale for every row. A fixed log scale
    // makes equal percentage moves legible both near half price and at the ceiling.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MarketSpark : MaskableGraphic
    {
        private OreMarket history;
        private byte ore;
        private long tick = -1;

        internal void Show(OreMarket market, byte id)
        {
            if (history == market && ore == id && tick == market.TickIndex) return;
            history = market;
            ore = id;
            tick = market.TickIndex;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (history == null || ore == 0) return;
            var r = rectTransform.rect;
            float Height(int rate) => r.yMin + 4 + Mathf.Round((r.height - 8) * Mathf.Log10(rate / (float)OreMarket.Floor));
            float reference = Height(OreMarket.Par);
            for (float x = r.xMin; x + 5 <= r.xMax; x += 10)
                Block(mesh, x, reference, 5, 2, MineArt.Steel);

            float step = (r.width - 8) / (OreMarket.HistorySize - 1);
            float right = r.xMax - 4;
            int rate = history.Rate(ore), previous = history.Rate(ore, 1);
            Color line = rate > previous ? Theme.Positive : rate < previous ? Theme.Danger : Theme.Info;
            float last = Height(rate), y = last;
            for (int i = 1; i < history.Samples; ++i)
            {
                float x = right - Mathf.Round(i * step);
                float next = Height(history.Rate(ore, i));
                float end = right - Mathf.Round((i - 1) * step);
                // Stay on the pixel grid, even for a one-tick crash.
                float prev = y;
                for (float j = end; j > x; --j)
                {
                    float p = Mathf.Round(Mathf.Lerp(y, next, (end - j + 1) / (end - x)));
                    Block(mesh, j - 1, Mathf.Min(p, prev) - 1, 2, Mathf.Abs(p - prev) + 3, line);
                    prev = p;
                }
                y = next;
            }
            Block(mesh, right - 3, last - 3, 7, 7, Theme.Bone);
        }

        private static void Block(VertexHelper mesh, float x, float y, float w, float h, Color32 ink)
        {
            int n = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x,y), ink, Vector2.zero);
            mesh.AddVert(new Vector3(x,y+h), ink, Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y+h), ink, Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y), ink, Vector2.zero);
            mesh.AddTriangle(n,n+1,n+2);
            mesh.AddTriangle(n,n+2,n+3);
        }
    }
}
