using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Stage rules: the sticks in the air and the flash where one goes off. A handful of pooled sprites.</summary>
    public sealed class DynamiteView : MonoBehaviour
    {
        private const int StickOrder = 260;
        private const float StickMeters = 0.34f;
        private const float FlashSeconds = 0.28f;
        /// <summary>The icon is drawn white for the HUD: in the world a stick is red, and flares as the fuse runs out.</summary>
        private static readonly Color StickColor = new Color(0.86f, 0.24f, 0.2f, 1f);
        private static readonly Color LitColor = new Color(1f, 0.78f, 0.4f, 1f);

        private sealed class Flash
        {
            public SpriteRenderer Renderer;
            public double X;
            public double Y;
            public float Radius;
            public float Age;
        }

        private GameWorld world;
        /// <summary>For the stick still in a hand: it is drawn on the thrower's hand through the wind-up.</summary>
        public CharacterViewManager Characters;
        private WorldOrigin origin;
        private Sprite stick;
        private Sprite disc;
        private readonly List<SpriteRenderer> sticks = new List<SpriteRenderer>();
        private readonly List<Flash> flashes = new List<Flash>();
        private readonly Stack<Flash> idle = new Stack<Flash>();

        public void Init(GameWorld w, WorldOrigin o, DeepMineCatalog catalog)
        {
            world = w;
            origin = o;
            stick = catalog.Sprite("UI/Icons/dynamite.png");
            disc = catalog.Sprite("UIComponents/Circle.png");
            w.DynamiteBlast += OnBlast;
        }

        private void OnDestroy()
        {
            if (world != null)
            {
                world.DynamiteBlast -= OnBlast;
            }
        }

        private SpriteRenderer NewSprite(string name, Sprite s)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            SpriteRenderer r = go.AddComponent<SpriteRenderer>();
            r.sharedMaterial = RenderMaterials.Unlit;
            r.sortingOrder = StickOrder;
            r.sprite = s;
            return r;
        }

        private void OnBlast(double x, double y, float radius)
        {
            Flash f = idle.Count > 0 ? idle.Pop() : new Flash();
            if (f.Renderer == null)
            {
                f.Renderer = NewSprite("Flash", disc);
            }
            f.X = x;
            f.Y = y;
            f.Radius = radius;
            f.Age = 0f;
            f.Renderer.enabled = true;
            flashes.Add(f);
        }

        public void Tick(float dt)
        {
            List<Dynamite> live = world.Dynamites;
            while (sticks.Count < live.Count)
            {
                sticks.Add(NewSprite("Stick", stick));
            }
            for (int i = 0; i < sticks.Count; i++)
            {
                SpriteRenderer r = sticks[i];
                bool on = i < live.Count && stick != null;
                if (r.enabled != on)
                {
                    r.enabled = on;
                }
                if (!on)
                { continue; }
                Dynamite d = live[i];
                float size = StickMeters / Mathf.Max(0.01f, stick.bounds.size.x);
                Transform t = r.transform;
                Vector3 hand;
                if (d.Held > 0f && Characters != null && Characters.TryGetHand(d.Thrower.Id, out hand))
                {
                    t.position = new Vector3(hand.x, hand.y, t.position.z);
                }
                else
                {
                    t.localPosition = origin.ToUnity(d.X, d.Y + 0.08, 0f);
                }
                t.localScale = new Vector3(size, size, 1f);
                // A lit fuse: the stick blinks faster as it runs out.
                r.color = d.Resting && Mathf.Repeat(d.Fuse * 6f, 1f) < 0.5f ? LitColor : StickColor;
            }
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                Flash f = flashes[i];
                f.Age += dt;
                float k = f.Age / FlashSeconds;
                if (k >= 1f || disc == null)
                {
                    f.Renderer.enabled = false;
                    flashes.RemoveAt(i);
                    idle.Push(f);
                    continue;
                }
                float grow = 0.45f + 0.55f * (1f - (1f - k) * (1f - k));
                float size = 2f * f.Radius * grow / Mathf.Max(0.01f, disc.bounds.size.x);
                Transform t = f.Renderer.transform;
                t.localPosition = origin.ToUnity(f.X, f.Y, 0f);
                t.localScale = new Vector3(size, size, 1f);
                f.Renderer.color = new Color(1f, 0.86f, 0.55f, 0.8f * (1f - k));
            }
        }
    }
}
