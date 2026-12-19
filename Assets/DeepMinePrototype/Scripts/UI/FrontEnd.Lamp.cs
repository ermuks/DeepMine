using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private RectTransform lampRoot, lampEntry;
        private LampCutaway lampMap;
        private UiKit.UiButton lampSave, lampZoomIn, lampZoomOut;
        private Text lampPlace, lampSize, lampHint;
        private bool lampMoved;

        public bool LampOpen => lampRoot != null;
        public RectTransform LampEntryRect => lampEntry != null && lampEntry.gameObject.activeInHierarchy ? lampEntry : null;
        public RectTransform LampChartRect => LampOpen ? lampMap.Sheet : null;
        public RectTransform LampApplyRect => LampOpen ? lampSave.Rt : null;

        private string LampCaption => ColonyText("광산 등잔", "Mine lantern", "鉱山ランタン");

        private void AddTitleLamp(RectTransform scene)
        {
            if (!w.HasLamp) return;
            // Pin the brass shade to the hanging ring on the existing illustration.
            var lit = UiKit.Rect("My mine lantern", scene);
            var face = lit.gameObject.AddComponent<RawImage>();
            face.raycastTarget = false;
            var tex = LampCutaway.Paper("First oil", LampCutaway.LampW, LampCutaway.LampH);
            face.texture = tex;
            LampCutaway.Engrave(tex, Convert.FromBase64String(w.CaptureMineLamp().stencil), w.PressureLamp);
            lit.gameObject.AddComponent<LampTextureOwner>().Image = tex;
            var point = new Vector2(MineArt.LampX / MineArt.ValleyWidth, 1 - 145f / MineArt.ValleyHeight);
            lit.anchorMin = new Vector2(point.x - LampCutaway.LampW * .375f / MineArt.ValleyWidth,
                point.y - LampCutaway.LampH * .75f / MineArt.ValleyHeight);
            lit.anchorMax = new Vector2(point.x + LampCutaway.LampW * .375f / MineArt.ValleyWidth, point.y);
            lit.offsetMin = lit.offsetMax = Vector2.zero;
        }

        private void TickLamp()
        {
            if (LampOpen)
            {
                if (w.StagePhase != StagePhase.Hub || host.MenuOpen || !w.OilPipeInstalled) CloseLamp();
                else if (lampMoved) RefreshLamp();
                return;
            }
            if (hubOil == null || !w.OilPipeInstalled || lampEntry != null && lampEntry.parent == hubOil.Rt.parent) return;
            const float half = (HubActionWidth - 12) / 2;
            UiKit.TopLeft(hubOil.Rt, 0, 0, half, 52);
            var entry = UiKit.Button(hubOil.Rt.parent, UiKit.Ic("map"), LampCaption,
                Theme.F18, ButtonKind.Secondary, OpenLamp);
            MineArt.ShiftButton(entry);
            lampEntry = entry.Rt;
            lampEntry.name = "OpenLamp";
            UiKit.TopLeft(lampEntry, half+12, 0, half, 52);
        }

        private static Text FieldText(Transform parent, string value, float x, float y, float width, float h, int size,
            Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var text = UiKit.Line(parent, value, size, color, anchor);
            UiKit.TopLeft(text.rectTransform, x, y, width, h);
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Min(size, 14);
            text.resizeTextMaxSize = size;
            return text;
        }

        private static RectTransform FieldFrame(RectTransform parent, string name, float x, float y, float width,
            float height, bool outer = false)
        {
            var frame = UiKit.Rect(name, parent);
            UiKit.TopLeft(frame, x, y, width, height);
            if (outer) MineArt.ShiftPlate(frame, true);
            else MineArt.ShiftInset(frame);
            return frame;
        }

        private void OpenLamp()
        {
            if (LampOpen || !w.OilPipeInstalled || w.StagePhase != StagePhase.Hub || stageBusy || ConfirmOpen ||
                host.MenuOpen || SystemOpen || (OilEndingOpen && !OilEndingFinished)) return;
            if (OilEndingOpen) CloseOilEnding();
            CloseColonyMap();
            lampRoot = UiKit.Rect("Lamp workshop", layer);
            MineAudio.Cue("open");
            UiKit.Stretch(lampRoot, 0, 0, 0, 0);
            UiKit.OwnCanvas(lampRoot, true);
            var dusk = UiKit.Flat("Twilight", lampRoot, new Color(.05f, .04f, .11f, .86f));
            dusk.raycastTarget = true;
            UiKit.Stretch(dusk.rectTransform, 0, 0, 0, 0);

            var board = FieldFrame(lampRoot, "Lantern", 0, 0, 1184, 706, true);
            UiKit.Center(board, 0, 0, 1184, 706);
            FieldText(board,LampCaption,32,16,316,52,Theme.F24,Theme.Amber);
            FieldText(board,ColonyText("남기고 싶은 굴을 틀 안에 맞춰 보세요",
                "Frame a tunnel to keep in your lamp", "残したい坑道を枠に合わせます"),
                296,16,590,52,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            var close = UiKit.IconButton(board,UiKit.Ic("close"),44,ButtonKind.Secondary,() => StageBack());
            UiKit.TopLeft(close.Rt,1114,20,44,44);
            MineArt.ShiftButton(close);

            FieldFrame(board,"Survey",26,91,732,492);
            var plot = UiKit.Rect("Mine cutaway",board);
            UiKit.TopLeft(plot,32,97,720,480);
            var art = FieldFrame(board,"Lantern preview",782,91,376,492);
            FieldText(art,w.PressureLamp ? ColonyText("물보라 등잔","Spray lantern","しぶきの灯り") :
                ColonyText("황동 등잔","Brass lantern","真鍮の灯り"),
                14,16,348,42,Theme.F18,w.PressureLamp ? Theme.Info : Theme.Amber,TextAnchor.MiddleCenter);
            var portrait = UiKit.Rect("Brass lantern",art).gameObject.AddComponent<RawImage>();
            portrait.raycastTarget = false;
            UiKit.TopLeft(portrait.rectTransform,32,68,312,264);
            lampPlace = FieldText(art,"",12,344,352,32,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            lampSize = FieldText(art,"",12,382,352,28,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);
            lampHint = FieldText(art,"",12,426,352,46,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);
            lampMap = plot.gameObject.AddComponent<LampCutaway>();
            lampMap.Init(w,portrait,() => lampMoved = true);
            var first = w.CaptureMineLamp();
            if (w.HasLamp) lampMap.Move(first.centerX,first.centerY,first.pitch);
            else if (w.LatestPassage != null) lampMap.Move((int)(100*w.LatestPassage.X),(int)(100*w.LatestPassage.Y),16);
            else lampMap.AtPost(0);
            lampZoomOut = UiKit.IconButton(board,UiKit.Ic("minus"),48,ButtonKind.Secondary,() => lampMap.Zoom(false));
            lampZoomIn = UiKit.IconButton(board,UiKit.Ic("plus"),48,ButtonKind.Secondary,() => lampMap.Zoom(true));
            UiKit.TopLeft(lampZoomOut.Rt,32,615,48,48);
            UiKit.TopLeft(lampZoomIn.Rt,88,615,48,48);
            MineArt.ShiftButton(lampZoomOut);
            MineArt.ShiftButton(lampZoomIn);
            var prev = UiKit.Button(board,null,ColonyText("위 거점","Post above","上の拠点"),Theme.F15,
                ButtonKind.Secondary,() => lampMap.AtPost(-1));
            var next = UiKit.Button(board,null,ColonyText("아래 거점","Post below","下の拠点"),Theme.F15,
                ButtonKind.Secondary,() => lampMap.AtPost(1));
            UiKit.TopLeft(prev.Rt,152,615,122,48);
            UiKit.TopLeft(next.Rt,282,615,122,48);
            MineArt.ShiftButton(prev);
            MineArt.ShiftButton(next);
            FieldText(board,ColonyText("드래그 이동   ·   휠 확대   ·   클릭 중심",
                "Drag to pan  ·  Scroll to zoom  ·  Click to center","ドラッグで移動  ·  ホイールで拡大  ·  クリックで中央"),
                418,611,334,56,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);
            if (w.HasLamp)
            {
                var reset = UiKit.Button(board,null,ColonyText("원래 등잔","Original","元の灯り"),Theme.F15,ButtonKind.Secondary,() =>
                {
                    w.RemoveLamp();
                    host.SaveGame();
                    CloseLamp();
                });
                UiKit.TopLeft(reset.Rt,782,609,126,60);
                MineArt.ShiftButton(reset);
            }
            lampSave=UiKit.Button(board,UiKit.Ic("check"),ColonyText("메인에 걸기","Hang on title","タイトルに飾る"),
                Theme.F18,ButtonKind.Light,() =>
                {
                    if (!w.EngraveLamp(lampMap.X,lampMap.Y,lampMap.Pitch)) return;
                    MineAudio.Cue("upgrade");
                    host.SaveGame();
                    CloseLamp();
                });
            UiKit.TopLeft(lampSave.Rt,w.HasLamp?920:782,609,w.HasLamp?238:376,60);
            MineArt.ShiftButton(lampSave);
            RefreshLamp();
        }

        private void RefreshLamp()
        {
            lampMoved=false;
            bool ready=lampMap.Draw();
            lampPlace.text=ColonyText("깊이 ","Depth ","深さ ")+UiFmt.Length(-lampMap.Y*.01);
            lampSize.text=UiFmt.Length(GameWorld.LampWidth*lampMap.Pitch*.01)+"  ×  "+
                UiFmt.Length(GameWorld.LampHeight*lampMap.Pitch*.01);
            lampHint.text=ready?ColonyText("메인 화면에 이 단면을 남깁니다","Keep this cutaway on the title screen","この断面をタイトル画面に残します"):
                ColonyText("굴과 벽이 함께 보이게 맞춰 보세요","Include both tunnel and rock","坑道と壁を一緒に収めてください");
            lampHint.color=ready?Theme.Positive:Theme.Amber;
            lampSave.SetInteractable(ready);
            lampZoomIn.SetInteractable(lampMap.Pitch>4);
            lampZoomOut.SetInteractable(lampMap.Pitch<128);
        }

        private void CloseLamp()
        {
            if (!LampOpen) return;
            lampRoot.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(lampRoot.gameObject);
            lampRoot=null;
            lampMap=null;
            lampSave=lampZoomIn=lampZoomOut=null;
            lampPlace=lampSize=lampHint=null;
        }
    }

    internal sealed class LampTextureOwner : MonoBehaviour
    {
        internal Texture2D Image;
        private void OnDestroy() { if (Image != null) Destroy(Image); }
    }

    /// <summary>Non-stretched colony cutaway. Preview, engraving and title use identical sample coordinates.</summary>
    internal sealed class LampCutaway : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        internal const int LampW=52,LampH=44;
        private const int Width=180,Height=120;
        private GameWorld w;
        private Texture2D paper, shade;
        private readonly Color32[] ink=new Color32[Width*Height];
        private Action changed;
        private Vector2 dragStart;
        private int fromX,fromY;
        internal RectTransform Sheet => (RectTransform)transform;
        internal int X { get; private set; }
        internal int Y { get; private set; }
        internal int Pitch { get; private set; }

        internal static Texture2D Paper(string name,int width,int height) =>
            new Texture2D(width,height,TextureFormat.RGBA32,false)
            { name=name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp };

        internal void Init(GameWorld world,RawImage art,Action update)
        {
            w=world;
            changed=update;
            var raw=gameObject.AddComponent<RawImage>();
            raw.texture=paper=Paper("Lamp map",Width,Height);
            raw.raycastTarget=true;
            art.texture=shade=Paper("Brass shade",LampW,LampH);
        }

        private void OnDestroy()
        {
            if (paper!=null) Destroy(paper);
            if (shade!=null) Destroy(shade);
        }

        internal void Move(int x,int y,int pitch)
        {
            Pitch=Mathf.Clamp(pitch,4,128);
            Y=Mathf.Clamp(y,-Mathf.RoundToInt((float)w.StageGoalDepth*100),0);
            int left=w.Terrain.ModifiedChunkCount>0 ? w.Terrain.ModifiedMinChunkX * WorldConstants.ChunkSize : -800;
            int right=w.Terrain.ModifiedChunkCount>0 ? (w.Terrain.ModifiedMaxChunkX+1)*WorldConstants.ChunkSize : 800;
            X=Mathf.Clamp(x,left-20*Pitch,right+20*Pitch);
            changed();
        }

        internal void AtPost(int dir)
        {
            var posts=w.ColonyDepots;
            int index=-1;
            double best=double.MaxValue;
            for (int i=0;i<posts.Count;i++)
            {
                double dist=-posts[i].Y+Y;
                if ((dir<0&&dist>=-40)||(dir>0&&dist<=40)) continue;
                if (Math.Abs(dist)>=best) continue;
                best=Math.Abs(dist);
                index=i;
            }
            if(index>=0)
            {
                var post=posts[index];
                Move(post.X+(post.Y==0?540:0),post.Y,Pitch==0?16:Pitch);
            }
            else if (dir<0) Move(540,0,Pitch);
            else Move((int)(100*w.Player.Motor.X),(int)(100*w.Player.Motor.Y),Pitch==0?16:Pitch);
        }

        internal void Zoom(bool up) => Move(X,Y,up?Pitch/2:Pitch*2);
        private Vector2 Relative(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Sheet,e.position,e.pressEventCamera??e.enterEventCamera,out var p);
            return (p-Sheet.rect.center)*.25f;
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging||e.button!=PointerEventData.InputButton.Left)return;
            var v=Relative(e)*Pitch;
            Move(X+Mathf.RoundToInt(v.x),Y+Mathf.RoundToInt(v.y),Pitch);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            dragStart=Relative(e);
            fromX=X; fromY=Y;
        }

        public void OnDrag(PointerEventData e)
        {
            var v=(Relative(e)-dragStart)*Pitch;
            Move(fromX-Mathf.RoundToInt(v.x),fromY-Mathf.RoundToInt(v.y),Pitch);
        }

        public void OnScroll(PointerEventData e) => Zoom(e.scrollDelta.y>0);

        internal bool Draw()
        {
            const int dx=(Width-GameWorld.LampWidth)/2,dy=(Height-GameWorld.LampHeight)/2;
            for(int j=0;j<Height;j++)
            for(int i=0;i<Width;i++)
            {
                int x=X+(i-Width/2)*Pitch+Pitch/2,y=Y+(j-Height/2)*Pitch+Pitch/2;
                bool selected=i>=dx&&i<Width-dx&&j>=dy&&j<Height-dy;
                bool edge=(i==dx-1||i==Width-dx)&&j>=dy-1&&j<=Height-dy ||
                    (j==dy-1||j==Height-dy)&&i>=dx-1&&i<=Width-dx;
                int shadeTone=y>=0?0x37334c:(i%10==0||j%10==0?0x29273b:0x211f30);
                int color=w.LampAir(x,y)?(selected?0xffdd83:0x9688a0):(selected?0x432939:shadeTone);
                ink[i+j*Width]=MineArt.Paint(edge?0xf7953e:color);
            }
            paper.SetPixels32(ink);
            paper.Apply(false);
            var mask=w.PreviewLamp(X,Y,Pitch);
            Engrave(shade,mask,w.PressureLamp);
            return GameWorld.LampReadable(mask);
        }

        internal static void Engrave(Texture2D tex,byte[] mask,bool pressure)
        {
            var p=new Color32[LampW*LampH];
            void Box(int x,int y,int width,int height,int rgb)
            {
                Color32 c=MineArt.Paint(rgb);
                for(int j=y;j<y+height;j++)
                for(int i=x;i<x+width;i++) p[i+j*LampW]=c;
            }
            int dark=pressure?0x101b31:0x201723, copper=pressure?0x285776:0x91492c;
            int bronze=pressure?0x3989a1:0xc86c30, gold=pressure?0x80e5db:0xf6ac46;
            Box(23,40,6,4,dark); Box(24,41,4,2,gold);
            Box(11,39,30,2,dark); Box(12,39,28,1,copper);
            Box(6,37,40,2,dark); Box(7,37,38,1,bronze);
            Box(0,34,52,3,dark); Box(1,35,50,1,gold);
            Box(2,3,48,32,dark); Box(3,4,46,30,copper); Box(4,5,44,29,dark);
            Box(0,1,52,3,dark); Box(1,2,50,1,bronze);
            Box(7,0,38,1,dark);
            // A pair of rising sprays changes the silhouette without touching the stencil.
            if(pressure) for(int i=0;i<2;i++)
            {
                int x=i==0?4:44;
                Box(x,39,4,2,dark); Box(x+1,40,2,1,gold);
                Box(i==0?9:40,41,3,3,dark); Box(i==0?10:41,42,1,1,gold);
            }
            for(int k=0;k<4;k++) Box(k%2==0?3:48,k<2?4:33,1,1,0xffdf88);
            for(int j=0;j<GameWorld.LampHeight;j++)
            for(int i=0;i<GameWorld.LampWidth;i++)
            {
                bool lit=GameWorld.LampBit(mask,i,j);
                bool rim=GameWorld.LampBit(mask,i,j+1)||GameWorld.LampBit(mask,i,j-1)||
                    GameWorld.LampBit(mask,i+1,j)||GameWorld.LampBit(mask,i-1,j);
                int light=pressure ? (j>19?0x77eef7:j>6?0xe5fff4:0x4ddfca)
                                   : (j>19?0xffb13e:j>6?0xffe582:0xff9b34);
                int shadow=pressure?(rim?0x287087:0x14263d):(rim?0x96402a:0x392131);
                Box(i+6,j+5,1,1,lit?light:shadow);
            }
            tex.SetPixels32(p);
            tex.Apply(false);
        }
    }
}
