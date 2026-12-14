using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Immutable local artwork shared by every miner. No frame textures or pose uploads.</summary>
    internal sealed class MinerPartAtlas : System.IDisposable
    {
        public const float Ppu = 24f / BalanceData.ArtHeightMeters;
        // One atlas texel per dot, including the material-coloured outlines.
        private const int Cell = 32, Centre = Cell / 2;
        private const int Columns = 8, RowsPerVariant = 4;
        private const int Variants = 7, Joints = (int)RigJoint.Count;
        private static readonly RigJoint[] RearParts = {
            RigJoint.Head, RigJoint.Helmet, RigJoint.AntennaFar, RigJoint.Backpack,
            RigJoint.Torso, RigJoint.NearBoot, RigJoint.FarBoot
        };
        private readonly Sprite[,] front = new Sprite[Variants, Joints];
        private readonly Sprite[,] rear = new Sprite[Variants, Joints];
        private readonly Sprite[] blink = new Sprite[Variants];
        private readonly List<Sprite> sprites = new List<Sprite>();
        private readonly Color32[] drawing = new Color32[Cell * Cell];
        private Texture2D texture;

        public Sprite Front(int id, RigJoint joint) => front[id, (int)joint];
        public Sprite Rear(int id, RigJoint joint) => rear[id, (int)joint];
        public Sprite Blink(int id) => blink[id];

        public MinerPartAtlas()
        {
            texture = new Texture2D(Columns * Cell, RowsPerVariant * Variants * Cell, TextureFormat.RGBA32, false)
            {
                name = "Miner parts", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[Cell * Cell];
            for (int id = 0; id < Variants; id++)
            {
                for (int j = 0; j < Joints; j++)
                    front[id, j] = Make(pixels, id, (RigJoint)j);
                foreach (var joint in RearParts)
                    rear[id, (int)joint] = Make(pixels, id, joint, back: true);
                blink[id] = Make(pixels, id, RigJoint.Head, blink: true);
            }
            texture.Apply(false, true);
        }

        private Sprite Make(Color32[] pixels, int id, RigJoint joint, bool back = false, bool blink = false)
        {
            System.Array.Clear(pixels, 0, pixels.Length);
            System.Array.Clear(drawing, 0, drawing.Length);
            var painter = new MinerDots(drawing, Cell, Centre, Centre, id);
            Vector2 jointPivot = painter.DrawPart(joint, back, blink);
            FinishPart(joint, pixels);
            int x = sprites.Count % Columns * Cell, y = sprites.Count / Columns * Cell;
            texture.SetPixels32(x, y, Cell, Cell, pixels);

            // Trim the transparent quad, leaving one clear texel for edge antialiasing.
            int l = Cell, b = Cell, r = 0, t = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0) continue;
                l = Mathf.Min(l, i % Cell - 1);
                r = Mathf.Max(r, i % Cell + 2);
                b = Mathf.Min(b, i / Cell - 1);
                t = Mathf.Max(t, i / Cell + 2);
            }
            var bounds = new Rect(x + l, y + b, r - l, t - b);
            var pivot = new Vector2((Centre + jointPivot.x - l) / bounds.width,
                (Centre + jointPivot.y - b) / bounds.height);
            var sprite = Sprite.Create(texture, bounds, pivot, Ppu, 0, SpriteMeshType.FullRect);
            sprite.name = $"Miner {id} {joint}" + (back ? " rear" : blink ? " blink" : "");
            sprite.hideFlags = HideFlags.HideAndDontSave;
            sprites.Add(sprite);
            return sprite;
        }

        // A material-coloured border surrounds each *finished* drawing. Interior
        // paint never generates seams. The far limbs sit in the body's shadow.
        private void FinishPart(RigJoint joint, Color32[] pixels)
        {
            Color32 ink = joint switch
            {
                RigJoint.Helmet => new Color32(114, 54, 40, 255),
                RigJoint.AntennaNear or RigJoint.AntennaFar => new Color32(93, 50, 58, 255),
                RigJoint.Pickaxe => new Color32(43, 54, 78, 255),
                RigJoint.NearHand or RigJoint.FarHand or RigJoint.Backpack => new Color32(103, 46, 38, 255),
                RigJoint.NearBoot or RigJoint.FarBoot or RigJoint.Pelvis => new Color32(73, 39, 52, 255),
                RigJoint.NearUpperArm or RigJoint.FarUpperArm or RigJoint.Neck => new Color32(110, 48, 45, 255),
                _ => new Color32(44, 39, 72, 255)
            };
            // The pick arm (Near in the clips) sits behind the supporting arm.
            bool shaded = joint is RigJoint.FarBoot or RigJoint.NearHand or RigJoint.NearUpperArm or
                RigJoint.NearForearm or RigJoint.FarUpperLeg or RigJoint.FarLowerLeg or RigJoint.AntennaFar;
            // Read the original mask so the rim never grows into a second dot.
            for (int i = Cell; i < drawing.Length - Cell; ++i)
            {
                Color32 c = drawing[i];
                if (c.a != 0)
                {
                    pixels[i] = shaded
                        ? new Color32((byte)(c.r * .75f), (byte)(c.g * .76f), (byte)(c.b * .88f), 255)
                        : c;
                }
                else if (drawing[i - 1].a != 0 || drawing[i + 1].a != 0 ||
                         drawing[i - Cell].a != 0 || drawing[i + Cell].a != 0)
                    pixels[i] = ink;
            }
        }

        private static void Release(Object resource)
        {
            if (Application.isPlaying) Object.Destroy(resource);
            else Object.DestroyImmediate(resource);
        }

        public void Dispose()
        {
            foreach (var sprite in sprites) Release(sprite);
            sprites.Clear();
            if (texture != null) Release(texture);
        }
    }
}
