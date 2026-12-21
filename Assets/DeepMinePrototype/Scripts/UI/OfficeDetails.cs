using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // Scenery, silhouettes and glints use the very same top-left dots as
    // MineArt.Room. Only the interactive contour has a fine contrast edge.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class OfficeDetails : MaskableGraphic
    {
        private static readonly Color32 Ink = new Color32(21, 21, 42, 255);
        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        internal static readonly Color32 FocusInk = new Color32(123, 217, 255, 255);

        private static readonly int[][] Profiles =
        {
            new[] { 83,72, 83,69, 84,69, 84,68, 86,68, 86,66, 88,66, 88,59,
                    89,59, 89,58, 91,58, 91,57, 92,57, 92,56, 99,56, 99,57,
                    100,57, 100,61, 91,61, 91,66, 94,66, 94,68, 95,68, 95,65,
                    106,65, 106,68, 119,68, 119,93, 84,93, 84,72 },
            new[] { 210,44, 236,44, 236,92, 210,92 },
            new[] { 158,44, 206,44, 206,80, 158,80 },
            new[] { 9,38, 55,38, 55,63, 56,63, 56,66, 8,66, 8,63, 9,63 },
            new[] { 135,55, 136,55, 136,54, 137,54, 137,53, 147,53, 147,54,
                    148,54, 148,55, 149,55, 149,70, 135,70 },
            // Right side of the desk. The two drawers meet at dot 119.
            new[] { 119,68, 135,68, 135,70, 149,70, 149,68, 152,68,
                    152,69, 153,69, 153,72, 152,72, 152,93, 119,93 },
            // BathArt.Entry, based at (58,49) in the room's top-left grid.
            new[] { 59,49, 81,49, 81,57, 82,57, 82,61, 80,61, 80,63, 82,63,
                    82,71, 80,71, 80,90, 81,90, 81,93, 59,93, 59,90, 60,90,
                    60,71, 58,71, 58,63, 60,63, 60,61, 58,61, 58,57, 59,57 },
            // Terminal replaces the lamp. Its base meets the top of the desk.
            new[] { 85,49, 86,49, 86,48, 108,48, 108,49, 109,49, 109,66,
                    108,66, 108,68, 86,68, 86,66, 85,66 }
        };

        private static readonly int[] DeskWithTerminal =
            { 83,72, 83,69, 84,69, 84,68, 119,68, 119,93, 84,93, 84,72 };
        private bool HasTerminal => (activeProps & (1 << (int)OfficeItem.Market)) != 0;
        private int[] Outline(int i) => i == (int)OfficeItem.Desk && HasTerminal ? DeskWithTerminal : Profiles[i];

        private static readonly OfficeItem[] Sequence =
        {
            OfficeItem.Desk, OfficeItem.Board, OfficeItem.Door, OfficeItem.Ledger, OfficeItem.Window
        };
        private float time;
        private int frame = -1;
        private int focus = -1;
        private int activeProps;

        internal void Tick(int available, int selected, bool animate, float dt)
        {
            if (animate) time += Mathf.Min(dt, .08f);
            // A single brief cue, then stillness. Nothing flashes behind a label.
            int next = animate && time % 3.6f < 1.55f ? Mathf.FloorToInt(time * 24) : -1;
            if (frame == next && selected == focus && activeProps == available) return;
            frame = next;
            focus = selected;
            activeProps = available;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            // The ledger shares an edge with the desk. Paint the focused
            // contour last so that edge never cuts through the thicker stroke.
            for (int i = 0; i < Profiles.Length; ++i)
            {
                if ((activeProps & (1 << i)) == 0 || i == focus) continue;
                Stroke(mesh, Outline(i), 2, Ink);
                Stroke(mesh, Outline(i), 1, White);
            }
            if (focus >= 0)
            {
                var points = Outline(focus);
                Stroke(mesh, points, 5, Ink);
                Stroke(mesh, points, 3, FocusInk);
                return;
            }
            if (frame < 0) return;
            float t = (time % 3.6f) / 1.55f;
            float wave = Mathf.Sin(Mathf.PI * t);
            var item = Sequence[Mathf.FloorToInt(time / 3.6f) % Sequence.Length];
            if ((activeProps & (1 << (int)item)) == 0) return;
            switch (item)
            {
                case OfficeItem.Desk:
                    for (int i=0;!HasTerminal && i<8;i++)
                        Dot(mesh,93-i/2,62+i,5+(i/2)*2,1,
                            new Color32(255,224,120,(byte)((56-i*4)*wave)));
                    Glint(mesh,93,74,wave);
                    break;
                case OfficeItem.Board:
                    // The loose lower corner folds back in a draught.
                    int curl = Mathf.RoundToInt(wave*(3+Mathf.Sin(t*14)));
                    for (int i=0;i<curl;i++)
                    {
                        Dot(mesh,203-curl+i,61-i,curl-i,1,new Color32(163,86,54,255));
                        Dot(mesh,203-curl,61-curl+i,curl-i,1,new Color32(255,234,178,255));
                    }
                    break;
                case OfficeItem.Door:
                    for (int row=0;row<12;row++)
                    {
                        int x = Mathf.RoundToInt(208 + t*20) + row;
                        if (x>=220 && x<226) Dot(mesh,x,63-row,1,1,
                            new Color32(255,233,177,(byte)(145*wave)));
                    }
                    Glint(mesh,215,69,Mathf.Max(0,1-5*Mathf.Abs(t-.76f)));
                    break;
                case OfficeItem.Ledger:
                    Glint(mesh,141,59,wave);
                    break;
                case OfficeItem.Window:
                    Bird(mesh,t,0);
                    Bird(mesh,t-.13f,2);
                    break;
            }
        }

        private static void Bird(VertexHelper mesh, float t, int offset)
        {
            int x = Mathf.RoundToInt(8+50*t);
            int y = 56-Mathf.RoundToInt(3*t)+offset;
            int wing = Mathf.RoundToInt(Mathf.Sin(27*t));
            for (int i=-1;i<=1;i++)
            {
                int px = x+i;
                if (px<11 || px>52 || px==21 || px==31 || px==42) continue;
                Dot(mesh,px,y+(i==0?0:wing),1,1,new Color32(51,28,60,238));
            }
        }

        private static void Glint(VertexHelper mesh, int x, int y, float k)
        {
            if (k<=0) return;
            int r = Mathf.RoundToInt(2*k);
            var c = new Color32(255,249,194,(byte)(232*k));
            Dot(mesh,x-r,y,1+2*r,1,c);
            Dot(mesh,x,y-r,1,1+2*r,c);
        }

        private const int Unit = MineArt.OfficeDot;
        private const int Top = MineArt.OfficeRows*Unit - MineArt.OfficeBleed;

        private static void Dot(VertexHelper mesh, int x, int y, int w, int h, Color32 color)
        {
            Pixel(mesh,x*Unit,Top-(y+h)*Unit,w*Unit,h*Unit,color);
        }

        private static void Stroke(VertexHelper mesh, int[] p, int r, Color32 color)
        {
            for (int i=0;i<p.Length;i+=2)
            {
                int j=(i+2)%p.Length;
                Pixel(mesh,Mathf.Min(p[i],p[j])*Unit-r,Top-Mathf.Max(p[i+1],p[j+1])*Unit-r,
                    Mathf.Abs(p[i]-p[j])*Unit+2*r,Mathf.Abs(p[i+1]-p[j+1])*Unit+2*r,color);
            }
        }

        private static void Pixel(VertexHelper mesh, int x, int y, int w, int h, Color32 color)
        {
            int n = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x,y), color, Vector2.zero);
            mesh.AddVert(new Vector3(x,y+h), color, Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y+h), color, Vector2.zero);
            mesh.AddVert(new Vector3(x+w,y), color, Vector2.zero);
            mesh.AddTriangle(n,n+1,n+2);
            mesh.AddTriangle(n,n+2,n+3);
        }
    }
}
