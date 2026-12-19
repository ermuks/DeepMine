using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // One non-interactive mesh behind the original pixel sprite. Only rebuild
    // while the burst is moving; the reading state is completely still.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class RelicLight : MaskableGraphic
    {
        private Color tint;
        private float time = -1;
        private bool reduced;

        public Color Tint
        {
            set { tint = value; SetVerticesDirty(); }
        }

        public void Animate(float seconds, bool still)
        {
            float sample = still ? 1.6f : Mathf.Min(seconds,1.6f);
            if (sample == time && reduced == still) return;
            time = sample;
            reduced = still;
            SetVerticesDirty();
        }

        private static Color Alpha(Color ink, float a) { ink.a = a; return ink; }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color near, Color far)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(a, near, Vector2.zero);
            mesh.AddVert(b, near, Vector2.zero);
            mesh.AddVert(c, far, Vector2.zero);
            mesh.AddVert(d, far, Vector2.zero);
            mesh.AddTriangle(first,first+1,first+2);
            mesh.AddTriangle(first,first+2,first+3);
        }

        private static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));

        private static void Glow(VertexHelper mesh, Vector2 origin, Vector2 size, Color light)
        {
            const int sides=48;
            int first=mesh.currentVertCount;
            mesh.AddVert(origin,light,Vector2.zero);
            for (int i=0;i<sides;i++)
            {
                var p = Direction(i*Mathf.PI*2/sides);
                mesh.AddVert(origin + Vector2.Scale(p, size),Alpha(light,0),Vector2.zero);
                mesh.AddTriangle(first,first+1+i,first+1+(i+1)%sides);
            }
        }

        private static void Pixel(VertexHelper mesh, Vector2 p, int w, int h, Color ink)
        {
            float x = Mathf.Round(p.x), y = Mathf.Round(p.y);
            Quad(mesh,new Vector2(x-w,y-h),new Vector2(x+w,y-h),new Vector2(x+w,y+h),new Vector2(x-w,y+h),ink,ink);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float rise = Mathf.SmoothStep(0,1,Mathf.Clamp01((time-.04f)/.29f));
            float flash = reduced ? 0 : rise*(1-Mathf.SmoothStep(0,1,(time-.33f)/.4f));
            Color amber = new Color32(255,191,73,255);
            Color hue = Color.Lerp(amber,tint,.46f);
            Glow(mesh, new Vector2(0,-270), new Vector2(664,345), new Color(.035f,.02f,.10f,.89f));
            Glow(mesh,Vector2.zero,new Vector2(330,256)*(.55f+.45f*rise),Alpha(hue,.27f+.16f*flash));
            Glow(mesh,Vector2.zero,new Vector2(185,174)*rise,Alpha(hue,.43f+.2f*flash));
            for (int i=0; i<24; ++i)
            {
                float angle = i*Mathf.PI/12 + .09f*rise;
                float width = i%3==0 ? .084f : .037f;
                Vector2 left = Direction(angle-width), right = Direction(angle+width);
                float length = (i%3==0 ? 325 : 248) * (rise+.22f*flash);
                var size = new Vector2(length,length*.71f);
                Quad(mesh,left*26,right*26,Vector2.Scale(size,right),Vector2.Scale(size,left),
                    Alpha(hue,.22f+.24f*flash),Alpha(hue,0));
            }

            // Short minerals and four-point glints scatter out of the icon.
            for (int i=0;i<34;i++)
            {
                float age=Mathf.Clamp01((time-.19f-(i%5)*.04f)/(.7f+(i%7)*.08f));
                bool fixedStar=i%3==0;
                if (!fixedStar && (reduced || age>=1)) continue;
                float distance=1-(1-age)*(1-age)*(1-age);
                var direction=Direction(i*2.399963f);
                var p=Vector2.Scale(direction,new Vector2(1,.68f))*(54+distance*(128+i*37%90));
                if (!fixedStar) p.y-=age*age*66;
                float a=fixedStar ? rise*.86f : 4*age*(1-age);
                Color ink=Alpha(i%2==0 ? new Color32(255,237,167,255) : hue,a);
                int radius=2+i%2;
                Pixel(mesh,p,radius,radius,ink);
                if (fixedStar && i%2==0)
                {
                    Pixel(mesh,p,7,1,ink);
                    Pixel(mesh,p,1,9,ink);
                }
            }
        }
    }
}
