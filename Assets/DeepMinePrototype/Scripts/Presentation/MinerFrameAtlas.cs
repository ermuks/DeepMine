using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>One stable sprite per pooled rig. Upload each changed page once after all poses are drawn.</summary>
    internal sealed class MinerFrameAtlas : System.IDisposable
    {
        public const int Size = 56;
        public const int PivotX = 28;
        public const int PivotY = 14;
        public const float Ppu = 24f / BalanceData.ArtHeightMeters;

        private const int Columns = 8;
        private const int SlotsPerPage = Columns * Columns;

        private sealed class Page
        {
            public readonly Texture2D Texture = new Texture2D(Columns * Size, Columns * Size, TextureFormat.RGBA32, false)
            {
                name = "Miner frames",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            public bool Dirty;
        }

        private readonly List<Page> pages = new List<Page>();
        private readonly List<Sprite> sprites = new List<Sprite>();

        private static Vector2Int Origin(int slot)
        {
            return new Vector2Int(slot % Columns * Size, slot % SlotsPerPage / Columns * Size);
        }

        public int Reserve(out Sprite sprite)
        {
            int slot = sprites.Count;
            if (slot % SlotsPerPage == 0)
            {
                pages.Add(new Page());
            }
            Vector2Int p = Origin(slot);
            Vector2 pivot = new Vector2(PivotX, PivotY) / Size;
            sprite = Sprite.Create(pages[slot / SlotsPerPage].Texture, new Rect(p.x, p.y, Size, Size),
                pivot, Ppu, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            sprites.Add(sprite);
            return slot;
        }

        public void Write(int slot, Color32[] pixels)
        {
            Page page = pages[slot / SlotsPerPage];
            Vector2Int p = Origin(slot);
            page.Texture.SetPixels32(p.x, p.y, Size, Size, pixels);
            page.Dirty = true;
        }

        public void Flush()
        {
            foreach (Page page in pages)
            {
                if (!page.Dirty)
                { continue; }
                page.Texture.Apply(false, false);
                page.Dirty = false;
            }
        }

        private static void Release(Object resource)
        {
            if (Application.isPlaying)
            { Object.Destroy(resource); }
            else
            { Object.DestroyImmediate(resource); }
        }

        public void Dispose()
        {
            foreach (Sprite sprite in sprites)
            {
                Release(sprite);
            }
            foreach (Page page in pages)
            {
                Release(page.Texture);
            }
            sprites.Clear();
            pages.Clear();
        }
    }
}
