using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>Ambient motion on the title painting. No game agents, input or game clock.</summary>
    internal sealed class ValleyTramView : MonoBehaviour
    {
        private readonly Image[] baskets = new Image[MineArt.BasketCount];
        private RectTransform scene;
        private Image glow;
        private float time, scale;

        public void Init(RectTransform painting)
        {
            scene = painting;
            RectTransform layer = UiKit.Rect("Tram and lantern", scene);
            UiKit.Stretch(layer, 0, 0, 0, 0);
            UiKit.OwnCanvas(layer, false);
            for (int i=0; i<baskets.Length; i++) baskets[i] = Place(layer, MineArt.ValleyBasket);
            glow = Place(layer, MineArt.ValleyGlow);
            Draw();
        }

        private static Image Place(RectTransform layer, Sprite sprite)
        {
            RectTransform rt = UiKit.Rect(sprite.texture.name, layer);
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            rt.anchorMin = rt.anchorMax = Vector2.up;
            rt.pivot = new Vector2(sprite.pivot.x / sprite.rect.width, sprite.pivot.y / sprite.rect.height);
            return image;
        }

        private void LateUpdate()
        {
            if (DeviceSettings.ReduceMotion && scale == scene.rect.width / MineArt.ValleyWidth) return;
            if (!DeviceSettings.ReduceMotion) time += UiTime.Delta;
            Draw();
        }

        private void Draw()
        {
            float next = scene.rect.width / MineArt.ValleyWidth;
            if (next != scale)
            {
                scale = next;
                foreach (var basket in baskets) basket.rectTransform.sizeDelta = basket.sprite.rect.size * scale;
                glow.rectTransform.sizeDelta = glow.sprite.rect.size * scale;
                glow.rectTransform.anchoredPosition = new Vector2(MineArt.LampX, -MineArt.LampY) * scale;
            }
            for (int i=0; i<baskets.Length; i++)
            {
                Vector2 p = MineArt.BasketPosition(i, time, out float opacity);
                baskets[i].rectTransform.anchoredPosition = new Vector2(p.x, -p.y) * scale;
                baskets[i].color = new Color(1f,1f,1f,opacity);
            }
            glow.color = new Color(1f,1f,1f,MineArt.Lantern(time));
        }
    }
}
