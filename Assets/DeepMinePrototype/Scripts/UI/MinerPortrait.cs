using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>Standing UI pose. Anchor at the soles, with a whole number of screen pixels per dot.</summary>
    public sealed class MinerPortrait : MonoBehaviour
    {
        private static readonly Sprite[,] cache = new Sprite[7,5];
        public int Stars { get; private set; } = 1;
        private Image image;
        private int variant, zoom;
        private float height;
        public Sprite Sprite => image.sprite;

        public static MinerPortrait Badge(Transform parent, float size)
        {
            return Place(parent, 0, new Vector2(.5f, 0), new Vector2(0, 1), 1, size - 2);
        }

        public static MinerPortrait Place(Transform parent, int variant, Vector2 anchor, Vector2 soles,
            int zoom = 1, float height = 72f, int stars=1)
        {
            Image icon = UiKit.Icon(parent, null, height, Color.white);
            UiKit.Place(icon.rectTransform, anchor, anchor, new Vector2(.5f, 0), soles, Vector2.zero);
            MinerPortrait pose = icon.gameObject.AddComponent<MinerPortrait>();
            pose.image = icon;
            pose.zoom = zoom;
            pose.height = height;
            pose.Show(variant,stars);
            return pose;
        }

        public void Show(int id,int stars=1)
        {
            variant = Mathf.Clamp(id, 0, 6);
            Stars=Mathf.Clamp(stars,1,5);
            Fit(MineArt.RasterScale);
        }

        internal void Fit(float scale)
        {
            Sprite sprite = Standing(variant,Stars);
            image.sprite = sprite;
            int step = Mathf.Max(1, Mathf.FloorToInt((height * scale + .01f) / MinerDots.Height));
            image.rectTransform.sizeDelta = sprite.rect.size * (step * zoom / scale);
        }

        // One authored grid per outfit at every resolution, shared with the deployment preview.
        internal static Sprite Standing(int variant,int stars=1)
        {
            stars=Mathf.Clamp(stars,1,5);
            if (cache[variant,stars-1] != null) return cache[variant,stars-1];
            Texture2D t = new Texture2D(MinerDots.Width, MinerDots.Height, TextureFormat.RGBA32, false);
            t.name = "Miner " + variant;
            if(stars>1) t.name+=" star "+stars;
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            t.SetPixels32(Raster(variant,stars));
            t.Apply(false, true);
            Sprite s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, 0),
            MinerPartAtlas.Ppu, 0, SpriteMeshType.FullRect);
            s.name = t.name;
            return cache[variant,stars-1] = s;
        }

        public static Color32[] Raster(int id,int stars=1)
        {
            if ((uint)id >= 7) throw new System.ArgumentOutOfRangeException(nameof(id));
            var pixels = new Color32[MinerDots.Width * MinerDots.Height];
            var miner = new MinerDots(pixels, MinerDots.Width, MinerDots.Width / 2, 0, id,stars);
            miner.DrawPortrait();
            return pixels;
        }
    }
}
