using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    // Geometry uses the journal's design units. Lines and type stay crisp when
    // scaled, with no baked-in text or image slicing across the paper margin.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class TrainingPaper : MaskableGraphic
    {
        internal enum Style { Leather, Page, Note, Tab, Pointer }
        private Style style;
        private bool selected;
        private float tip;
        private static readonly Color32 Ink = new Color32(48, 28, 36, 255);
        private static readonly Color32 Cream = new Color32(255, 244, 195, 255);
        private static readonly Color32 White = new Color32(255, 251, 229, 255);

        internal static TrainingPaper Draw(RectTransform parent, Style kind)
        {
            var rt = UiKit.Rect(kind.ToString(), parent);
            UiKit.Stretch(rt, 0, 0, 0, 0);
            var paper = rt.gameObject.AddComponent<TrainingPaper>();
            paper.style = kind;
            paper.raycastTarget = false;
            return paper;
        }

        internal void Aim(float y)
        {
            if (Mathf.Abs(tip - y) < .5f) return;
            tip = y;
            SetVerticesDirty();
        }

        internal void SelectTab(bool active)
        {
            if (selected == active) return;
            selected = active;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            float w = r.width, h = r.height;
            void Fill(float x, float y, float width, float height, Color32 tint)
            {
                if (width <= 0 || height <= 0) return;
                int i = mesh.currentVertCount;
                float left = r.xMin + x, top = r.yMax - y;
                mesh.AddVert(new Vector3(left,top), tint, Vector2.zero);
                mesh.AddVert(new Vector3(left+width,top), tint, Vector2.zero);
                mesh.AddVert(new Vector3(left+width,top-height), tint, Vector2.zero);
                mesh.AddVert(new Vector3(left,top-height), tint, Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2);
                mesh.AddTriangle(i,i+2,i+3);
            }

            if (style == Style.Pointer)
            {
                // Speech tail stays outside the page. It never covers a sibling on a paired row.
                float start = Mathf.Clamp(tip, 45, h - 45);
                for (int j = 0; j < 2; j++)
                {
                    int i = mesh.currentVertCount;
                    Color32 c = j == 0 ? Ink : White;
                    mesh.AddVert(new Vector3(r.xMin+j*12, r.yMax-tip), c, Vector2.zero);
                    mesh.AddVert(new Vector3(r.xMax, r.yMax-start+23-j*5), c, Vector2.zero);
                    mesh.AddVert(new Vector3(r.xMax, r.yMax-start-23+j*5), c, Vector2.zero);
                    mesh.AddTriangle(i,i+1,i+2);
                }
                return;
            }
            if (style == Style.Leather)
            {
                Fill(0,0,w,h,new Color32(98,25,40,255));
                for (int j = 0; j < 18; j++)
                    Fill(0, j*h/18, w, h/18 + 1, new Color32(146,39,50,(byte)(135 - j * 7)));
                // Low-contrast flecks in the leather, away from the reading surface.
                uint seed = 1753;
                for (int i = 0; i < 2100; ++i)
                {
                    seed = unchecked(seed * 1664525u + 1013904223u);
                    float x = (seed & 65535) * w / 65536f, y = (seed >> 16) * h / 65536f;
                    Fill(x,y,3 + seed % 7,2,i % 2 == 0 ? new Color32(48,11,29,32) : new Color32(255,187,122,14));
                }
                for (int side=0; side<2; ++side)
                {
                    float x = side==0 ? 20 : w-22;
                    Fill(side==0 ? 0 : w-8,0,8,h,Ink);
                    for (int y=12; y<h; y+=20) Fill(x,y,2,11,new Color32(207,132,94,170));
                }
                return;
            }
            Fill(5,9,w,h,new Color32(27,14,26,98));
            Fill(0,4,w,h-8,Ink);
            Fill(4,0,w-8,h,Ink);
            Fill(4,4,w-8,h-8,new Color32(187,140,89,255));
            Fill(4,4,w-8,h-13,style==Style.Note ? White : Cream);
            if (style == Style.Note) return;
            var rule = new Color32(91,154,150,98);
            if (style == Style.Tab)
            {
                // Keep the ruled equipment sheet. Its coloured title band grows
                // into the compact tab when the categories fold up.
                Color32 face = MineArt.Paint(selected ? MineArt.SelectedFace : MineArt.OptionFace);
                Color32 edge = MineArt.Paint(selected ? 0xa45529 : MineArt.OptionShadow);
                float expanded = Mathf.InverseLerp(94,416,h);
                float top = Mathf.Lerp(4,181,expanded);
                float bottom = Mathf.Lerp(90,252,expanded);
                Fill(4,top,w-8,bottom-top,face);
                Fill(4,top,w-8,3,MineArt.Paint(selected ? 0xffefa5 : MineArt.OptionLip));
                Fill(4,bottom-5,w-8,5,edge);
                if (selected)
                {
                    Fill(w/2-45,bottom-13,90,4,Ink);
                    Fill(w/2-12,bottom-9,24,5,Ink);
                    Fill(w/2-7,bottom-4,14,5,Ink);
                }
                if (h>160)
                {
                    for(int y=252;y<h-20;y+=46) Fill(9,y,w-18,1,rule);
                    Fill(28,5,2,h-15,new Color32(207,113,87,130));
                    Fill(w/2-40,0,80,14,Ink);
                    Fill(w/2-37,0,74,10,new Color32(99,139,135,255));
                    Fill(w/2-24,-6,48,7,Ink);
                }
                return;
            }
            for (int y=30; y<h-12; y+=31) Fill(5,y,w-10,1,rule);
            Fill(68,5,2,h-15,new Color32(205,102,85,190));
            Fill(73,5,1,h-15,new Color32(205,102,85,105));
            for (int y=30; y<h-15; y+=62)
            {
                Fill(16,y-9,17,18,new Color32(193,154,101,255));
                Fill(18,y-7,13,14,Ink);
                Fill(-10,y-5,37,10,Ink);
                Fill(-8,y-3,33,6,new Color32(122,121,119,255));
                Fill(-6,y-3,29,2,new Color32(249,226,181,255));
            }
        }
    }

    internal sealed class NotebookHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Image Rim;
        public void OnPointerEnter(PointerEventData e)
        {
            if (e.dragging) return;
            Rim.enabled = true;
            MineAudio.EnterHover(this, e);
        }
        public void OnPointerExit(PointerEventData e) => OnDisable();
        private void OnDisable()
        {
            if (Rim != null) Rim.enabled = false;
            MineAudio.ExitHover(this);
        }
    }
}
