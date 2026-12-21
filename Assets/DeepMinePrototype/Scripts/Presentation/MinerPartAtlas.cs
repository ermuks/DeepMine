using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Shared miner artwork. Only an edited eye PNG triggers a texture update.</summary>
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
        // Helmets and packs have two views. A collar is drawn on the
        // worker's own overalls and shares its sprite in both views.
        private const int GearViews=4, Ranks=4;
        private const int RankRows=(Ranks*(GearViews+Variants)+Columns-1)/Columns;
        private readonly Sprite[,] metal = new Sprite[Ranks,GearViews];
        private readonly Sprite[,] uniforms = new Sprite[Ranks,Variants];
        private readonly Sprite[] blink = new Sprite[Variants];
        private readonly OfficeEyes artwork;
        private readonly Color32[] eyeBackground, eyeBuffer;
        private Vector2Int eyeOffset;
        private readonly Sprite[] eyes;
        private readonly List<Sprite> sprites = new List<Sprite>();
        private readonly Color32[] drawing = new Color32[Cell * Cell];
        private Texture2D texture;

        public Sprite Front(int id, RigJoint joint) => front[id, (int)joint];
        public Sprite Rear(int id, RigJoint joint) => rear[id, (int)joint];
        public Sprite Blink(int id) => blink[id];
        internal Sprite RankedPart(int variant,int stars,RigJoint joint,bool back)
        {
            if(stars<=1) return back ? Rear(variant,joint) : Front(variant,joint);
            if(joint==RigJoint.Torso) return uniforms[stars-2,variant];
            int column=joint==RigJoint.Helmet ? 0 : 2;
            return metal[stars-2,column+(back?1:0)];
        }
        internal Sprite Expression(MinerExpression mood, bool accent) =>
            eyes[(int)mood * 2 + (accent ? 1 : 0)];

        public MinerPartAtlas(bool office = false, string eyeDirectory = null)
        {
            // MenuMinerGraphic batches every joint into one mesh and texture.
            texture = new Texture2D(Columns * Cell, (RowsPerVariant * Variants+RankRows) * Cell, TextureFormat.RGBA32, false)
            {
                name = "Miner parts", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[Cell * Cell];
            if (office)
            {
                artwork = new OfficeEyes(eyeDirectory ?? OfficeEyes.FrameDirectory);
                eyes = new Sprite[OfficeEyes.Count];
                eyeBackground = new Color32[OfficeEyes.Width * OfficeEyes.Height];
                eyeBuffer = new Color32[eyeBackground.Length];
                MakeOfficeHeads(pixels);
                PaintEyes();
            }
            for (int id = 0; id < Variants; id++)
            {
                for (int j = 0; j < Joints; j++)
                    front[id, j] = office && j == (int)RigJoint.Head
                        ? Expression(MinerExpression.Normal, false) : Make(pixels, id, (RigJoint)j);
                foreach (var joint in RearParts)
                    rear[id, (int)joint] = Make(pixels, id, joint, back: true);
                blink[id] = office ? Expression(MinerExpression.Normal, true) : Make(pixels, id, RigJoint.Head, blink: true);
            }
            for(int i=0;i<Ranks;i++)
            {
                metal[i,0]=Make(pixels,1,RigJoint.Helmet,stars:i+2);
                metal[i,1]=Make(pixels,1,RigJoint.Helmet,back:true,stars:i+2);
                metal[i,2]=Make(pixels,1,RigJoint.Backpack,stars:i+2);
                metal[i,3]=Make(pixels,1,RigJoint.Backpack,back:true,stars:i+2);
                for(int id=0;id<Variants;id++)
                    uniforms[i,id]=Make(pixels,id,RigJoint.Torso,stars:i+2);
            }
            texture.Apply(false, !office);
        }

        // The enlarged head cells fit in the unused top three rows of the atlas.
        // Replicate the original face dots exactly. Only the PNG area has finer detail.
        private void MakeOfficeHeads(Color32[] pixels)
        {
            var painter = new MinerDots(drawing, Cell, Centre, Centre, 0);
            var origin = painter.DrawPart(RigJoint.Head, false, false, blankFace: true);
            FinishPart(RigJoint.Head, pixels);
            RectInt area = Trim(pixels);
            int w = area.width * 2, h = area.height * 2;
            int columns = texture.width / w;
            int yStart = texture.height - ((eyes.Length + columns - 1) / columns) * h;
            var pivot = new Vector2((Centre + origin.x - area.x) / area.width,
                (Centre + origin.y - area.y) / area.height);
            var face = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                face[y*w+x] = pixels[(area.y + y/2) * Cell + area.x + x/2];

            eyeOffset = new Vector2Int((Centre - 3 - area.x)*2, (Centre - area.y)*2);
            for (int y = 0; y < OfficeEyes.Height; y++)
                System.Array.Copy(face, (eyeOffset.y + y)*w + eyeOffset.x,
                    eyeBackground, y*OfficeEyes.Width, OfficeEyes.Width);

            for (int i = 0; i < eyes.Length; i++)
            {
                int x = i%columns*w, y = yStart + i/columns*h;
                texture.SetPixels32(x, y, w, h, face);
                var sprite = Sprite.Create(texture, new Rect(x,y,w,h), pivot, Ppu*2, 0, SpriteMeshType.FullRect);
                sprite.name = OfficeEyes.FileName(i);
                sprite.hideFlags = HideFlags.HideAndDontSave;
                eyes[i] = sprite;
            }
        }

        private void PaintEyes()
        {
            for (int i = 0; i < eyes.Length; i++)
            {
                var layer = artwork[i];
                for (int j = 0; j < eyeBuffer.Length; j++)
                {
                    Color32 p = layer == null ? default : layer[j];
                    byte alpha = p.a;
                    p.a = 255;
                    eyeBuffer[j] = Color32.Lerp(eyeBackground[j], p, alpha / 255f);
                }
                Rect rect = eyes[i].rect;
                texture.SetPixels32((int)rect.x + eyeOffset.x, (int)rect.y + eyeOffset.y,
                    OfficeEyes.Width, OfficeEyes.Height, eyeBuffer);
            }
        }

        internal bool RefreshEyes(double now)
        {
            if (artwork == null || !artwork.Refresh(now)) return false;
            PaintEyes();
            texture.Apply(false, false);
            return true;
        }

        private Sprite Make(Color32[] pixels, int id, RigJoint joint, bool back = false, bool blink = false,int stars=1)
        {
            System.Array.Clear(pixels, 0, pixels.Length);
            System.Array.Clear(drawing, 0, drawing.Length);
            var painter = new MinerDots(drawing, Cell, Centre, Centre, id,stars);
            Vector2 jointPivot = painter.DrawPart(joint, back, blink);
            FinishPart(joint, pixels, stars);
            int x = sprites.Count % Columns * Cell, y = sprites.Count / Columns * Cell;
            texture.SetPixels32(x, y, Cell, Cell, pixels);

            RectInt area = Trim(pixels);
            int l = area.x, b = area.y;
            var bounds = new Rect(x + l, y + b, area.width, area.height);
            var pivot = new Vector2((Centre + jointPivot.x - l) / bounds.width,
                (Centre + jointPivot.y - b) / bounds.height);
            var sprite = Sprite.Create(texture, bounds, pivot, Ppu, 0, SpriteMeshType.FullRect);
            sprite.name = $"Miner {id} {joint}" + (back ? " rear" : blink ? " blink" : "");
            if(stars>1) sprite.name+=" star "+stars;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            sprites.Add(sprite);
            return sprite;
        }

        private static RectInt Trim(Color32[] pixels)
        {
            // Leave one clear texel for edge antialiasing.
            int l = Cell, b = Cell, r = 0, t = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0) continue;
                l = Mathf.Min(l, i % Cell - 1);
                r = Mathf.Max(r, i % Cell + 2);
                b = Mathf.Min(b, i / Cell - 1);
                t = Mathf.Max(t, i / Cell + 2);
            }
            return new RectInt(l, b, r - l, t - b);
        }

        // A material-coloured border surrounds each *finished* drawing. Interior
        // paint never generates seams. The far limbs sit in the body's shadow.
        private void FinishPart(RigJoint joint, Color32[] pixels, int stars=1)
        {
            Color32 ink = joint switch
            {
                RigJoint.Helmet or RigJoint.Backpack when stars>1 => new Color32(35,33,43,255),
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
            if (eyes != null) foreach (var eye in eyes) Release(eye);
            if (texture != null) Release(texture);
        }
    }
}
