using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// The one "me" symbol (critique round 3, B1): a Positive diamond 12 x 12 px with a 1 px Ink900 edge, baked into one
    /// 14 x 14 point-filtered texture and shown 1:1. The same picture marks my miner in the world, on the map and in the
    /// depth chip ("my depth").
    /// </summary>
    public static class MeMark
    {
        public const int Size = 14;
        private static readonly Color32 Fill = new Color32(0x6C, 0xCB, 0x8B, 0xFF);
        private static readonly Color32 Edge = new Color32(0x0E, 0x12, 0x18, 0xFF);
        private static Texture2D texture;
        private static Sprite world;
        private static Sprite ui;

        /// <summary>For a SpriteRenderer at one texel per screen pixel: pivot on the diamond's lower tip.</summary>
        public static Sprite World
        {
            get
            {
                if (world == null)
                {
                    world = Sprite.Create(Texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 1f / Size), 1f, 0, SpriteMeshType.FullRect);
                }
                return world;
            }
        }

        /// <summary>For a UI image of 14 x 14 canvas units (drawn untinted).</summary>
        public static Sprite Ui
        {
            get
            {
                if (ui == null)
                {
                    ui = Sprite.Create(Texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                }
                return ui;
            }
        }

        private static Texture2D Texture
        {
            get
            {
                if (texture == null)
                {
                    texture = Make();
                }
                return texture;
            }
        }

        private static Texture2D Make()
        {
            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            // The fill is the 12 x 12 diamond one pixel in from every side (rows 2, 4 .. 12, 12 .. 4, 2 wide).
            bool[] fill = new bool[Size * Size];
            for (int y = 0; y < 12; y++)
            {
                for (int x = 0; x < 12; x++)
                {
                    fill[(y + 1) * Size + x + 1] = Mathf.Abs(x - 5.5f) + Mathf.Abs(y - 5.5f) <= 6f;
                }
            }
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32[] px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    if (fill[y * Size + x])
                    {
                        px[y * Size + x] = Fill;
                        continue;
                    }
                    bool edge = false;
                    for (int dy = -1; dy <= 1 && !edge; dy++)
                    {
                        for (int dx = -1; dx <= 1 && !edge; dx++)
                        {
                            int nx = x + dx;
                            int ny = y + dy;
                            edge = nx >= 0 && ny >= 0 && nx < Size && ny < Size && fill[ny * Size + nx];
                        }
                    }
                    px[y * Size + x] = edge ? Edge : clear;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
