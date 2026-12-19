using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // Unlike a favourite (one large, hollow toggle), these are small solid
    // gold punches on a dark metal bar. The bar grows with the star count.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class RankStars : MaskableGraphic
    {
        private static readonly string[] Small = {
            "...*...", "...*...", "..***..", "*******", ".*****.", ".**.**.", ".*...*."
        };
        private static readonly string[] Large = {
            "....*....", "...***...", "...***...", "*********", ".*******.",
            "..*****..", "..*****..", ".***.***.", ".*.....*."
        };

        private int rank;
        private bool centered;

        internal static RankStars Add(Transform parent, int stars, float x, float y,
            float width, float height, bool center=false)
        {
            var box=UiKit.Rect("Star rank",parent);
            UiKit.TopLeft(box,x,y,width,height);
            var badge=box.gameObject.AddComponent<RankStars>();
            badge.raycastTarget=false;
            badge.centered=center;
            badge.Set(stars);
            return badge;
        }

        internal void Set(int stars)
        {
            stars=Mathf.Clamp(stars,0,5);
            if (stars==rank) return;
            rank=stars;
            SetVerticesDirty();
        }

        private static void Quad(VertexHelper mesh,float x,float y,float w,float h,Color32 tint)
        {
            int i=mesh.currentVertCount;
            mesh.AddVert(new Vector3(x,y),tint,Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y),tint,Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y+h),tint,Vector2.zero);
            mesh.AddVert(new Vector3(x,y+h),tint,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (rank==0) return;
            Rect r=rectTransform.rect;
            float space=Mathf.Min(r.width/5f,r.height);
            if(space<=0f) return;
            // 80×16 and 120×24 use the seven-dot stamp, 100×20 and
            // 150×30 the nine-dot stamp. Do not stretch individual points.
            var pattern=Mathf.Floor(space/8)*8>Mathf.Floor(space/10)*10 ? Small : Large;
            float unit=Mathf.Floor(space/(pattern.Length+1));
            if(unit<1) unit=space/(pattern.Length+1);
            float cell=(pattern.Length+1)*unit;
            float x=centered ? r.xMin+Mathf.Floor((r.width-cell*rank)*.5f) : r.xMin;
            float top=r.yMax-Mathf.Floor((r.height-cell)*.5f);
            float pad=Mathf.Floor(unit*.5f);
            Quad(mesh,x,top-cell,rank*cell,cell,new Color32(42,28,44,255));
            for(int row=0;row<pattern.Length;row++)
            {
                string line=pattern[row];
                Color32 tint=row<2 ? new Color32(255,243,186,255) :
                    row<pattern.Length-2 ? new Color32(255,207,91,255) : new Color32(241,156,68,255);
                int start=-1;
                for(int col=0;col<=line.Length;col++)
                {
                    if(col<line.Length && line[col]=='*')
                    {
                        if(start<0) start=col;
                        continue;
                    }
                    if(start<0) continue;
                    for(int i=0;i<rank;i++)
                        Quad(mesh,x+pad+i*cell+start*unit,top-pad-(row+1)*unit,(col-start)*unit,unit,tint);
                    start=-1;
                }
            }
        }
    }
}
