using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DeepMine
{
    // Depth is the camera's position on a present-day survey, not a reenactment
    // of any individual's route. No input, terrain query or simulation on tick.
    internal sealed class OilAnimation
    {
        public const float Land = 11.5f, Reveal = 12.4f, Finish = 15.2f;
        private const int Sections = MineArt.OilAtlas.SectionCount;
        internal const int Header = 40;
        private readonly MineArt.OilAtlas atlas;
        private Vector2 lastSize;
        private readonly RectTransform stage, sky, bit;
        private readonly Image flash;
        private readonly RawImage upper,lower;
        private readonly RectTransform[] crew;
        private readonly RectTransform[] ticks = new RectTransform[3];
        private readonly Text[] metres = new Text[3];
        private readonly RectTransform[] depots;
        private readonly RectTransform[] sheets = new RectTransform[Sections];
        private readonly RawImage[] paper = new RawImage[Sections];
        private readonly RawImage[] lit = new RawImage[Sections];
        private readonly bool pressure;
        private readonly OilSurveyInput inspect;

        private static RawImage ImageOf(RectTransform root, string name, Texture2D texture)
        {
            var im = UiKit.Rect(name,root).gameObject.AddComponent<RawImage>();
            im.texture = texture;
            im.raycastTarget = false;
            return im;
        }

        public OilAnimation(RectTransform stage, RectTransform gallery, GameWorld w, bool pressure, System.Action<float> look)
        {
            this.stage = stage;
            this.pressure = pressure;
            atlas = new MineArt.OilAtlas(w,pressure);
            upper = ImageOf(stage,"Upper galleries",atlas.Upper);
            lower = ImageOf(stage,"Lower galleries",atlas.Lower);
            upper.gameObject.AddComponent<LampTextureOwner>().Image = atlas.Upper;
            lower.gameObject.AddComponent<LampTextureOwner>().Image = atlas.Lower;
            var valley = ImageOf(stage,"Our headframe",MineArt.MineHorizon);
            sky = valley.rectTransform;
            valley.uvRect = new Rect(0,52f/270f,1,218f/270f);

            depots = new RectTransform[atlas.Stations.Length / 2];
            for (int j=0; j<depots.Length; ++j)
            {
                var p = UiKit.Rect("Haul depot",stage);
                depots[j] = p;
                UiKit.Center(UiKit.Flat("Base",p,MineArt.Ink).rectTransform,0,0,38,30);
                UiKit.Center(UiKit.Flat("Brass",p,MineArt.Brass).rectTransform,0,0,32,24);
                UiKit.Center(UiKit.Flat("Window",p,MineArt.Ink).rectTransform,0,0,26,18);
                UiKit.Center(UiKit.Flat("Lamp",p,Theme.Amber).rectTransform,0,0,17,10);
                UiKit.Center(UiKit.Flat("Spark",p,Color.white).rectTransform,-3,2,9,6);
            }
            for (int j=0;j<ticks.Length;j++)
            {
                var label=ticks[j]=UiKit.Flat("Survey mark",stage,new Color(.05f,.05f,.12f,.78f)).rectTransform;
                metres[j]=UiKit.Line(label,"",Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
                UiKit.TopLeft(metres[j].rectTransform,0,0,86,32);
                UiKit.TopLeft(UiKit.Flat("Level",label,MineArt.Brass).rectTransform,86,14,34,4);
            }
            bit = UiKit.Icon(stage,MineArt.OilBit(pressure),264,Color.white).rectTransform;
            bit.name = "Oil drill";
            // Continue the feed pipe past the top of the frame throughout the strike.
            var steel = UiKit.Icon(bit,MineArt.OilStem(),36,Color.white);
            steel.preserveAspect=false;
            UiKit.Center(steel.rectTransform,0,132+1400,34,2801);
            flash = UiKit.Icon(stage,MineArt.OilImpact(pressure,0),432,Color.white);
            flash.name = "Oil strike";

            var glass=UiKit.Flat("Inspect galleries",stage,Color.clear);
            UiKit.Stretch(glass.rectTransform,0,0,0,0);
            glass.raycastTarget=true;
            inspect=glass.gameObject.AddComponent<OilSurveyInput>();
            inspect.Look=look;
            glass.gameObject.SetActive(false);

            var line=UiKit.Rect("Our miners",gallery.parent);
            UiKit.TopLeft(line,38,734,1420,78);
            crew=new RectTransform[w.Crew.ActiveCount];
            int n=0;
            foreach(var miner in w.Crew.Workers)
            {
                if (miner.Dismissing) continue;
                var portrait = UiKit.Icon(line,MinerPortrait.Standing(miner.Variant,miner.Stars),60,Color.white);
                portrait.name = "Miner "+miner.Id;
                crew[n++]=portrait.rectTransform;
            }
            for (int j=0; j<Sections; ++j)
            {
                var p = sheets[j] = UiKit.Rect("Mine section "+j,gallery);
                var edge = MineArt.Frame(p, MineArt.Ink);
                UiKit.Stretch(edge.rectTransform,-3,-3,-3,-3);
                var l = UiKit.Line(p,(j*200)+" – "+(j==4?"1,000":((j+1)*200).ToString())+" m",
                    Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
                UiKit.TopStrip(l.rectTransform,0,0,0,Header);
                var dark = paper[j] = ImageOf(p,"Mine print "+j,atlas.Print);
                if (j==0) dark.gameObject.AddComponent<LampTextureOwner>().Image = atlas.Print;
                UiKit.Stretch(dark.rectTransform,0,0,0,Header);
                var section = atlas.Sections[j];
                float total = atlas.Print.width;
                dark.uvRect = new Rect(section.x/total,0,section.width/total,1);
                dark.color = new Color(.38f,.35f,.52f);
                lit[j] = ImageOf(p,"Lit mine "+j,atlas.Print);
                lit[j].raycastTarget=true;
                var area=p.gameObject.AddComponent<OilSurveyInput>();
                area.Look=look;
                area.Section=j;
                area.Label=l;
                dark.raycastTarget=true;
                l.raycastTarget=true;
            }
        }

        private static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

        // Keep lateral motion continuous at each ten-metre survey sample.
        private static float Sample(float[] line, float d)
        {
            float f = d*.1f;
            int j = Mathf.Min(99,(int)f);
            float a=line[Mathf.Max(0,j-1)], b=line[j], c=line[j+1], e=line[Mathf.Min(100,j+2)];
            float t = f-j;
            return b + .5f*t*((c-a)+t*((2*a-5*b+4*c-e)+t*(3*(b-c)+e-a)));
        }

        public static float Depth(float t)
        {
            if (t < .6f) return 0;
            if (t < 2.6f) return 25*(t-.6f)*(t-.6f);
            if (t < 7.6f)
            {
                float f = (t-2.6f)/5;
                return 100 + f*(500 + f*(300-200*f));
            }
            if (t >= Land) return 1000;
            float k = (t-7.6f)/(Land-7.6f);
            return 700 + k*(390 + k*(120-210*k));
        }

        public void RefreshInspection()
        {
            if (lastSize != stage.rect.size) Travel(0,inspect.Depth,true);
        }

        public void Travel(float t, float d, bool studying=false)
        {
            if (inspect.gameObject.activeSelf!=studying) inspect.gameObject.SetActive(studying);
            float vw = stage.rect.width, vh = stage.rect.height;
            if (vw <= 0 || vh <= 0) return;
            float settle = Ease(947,1000,d);
            float x = Mathf.Lerp(Sample(atlas.Camera,d),atlas.Strike.x,settle);
            // Use one world-space zoom. Screen shape changes the visible extent,
            // never the ratio of horizontal to vertical metres.
            lastSize = stage.rect.size;
            float aspect = vw / vh;
            float h = Mathf.Lerp(27,66,Ease(0,150,d));
            if (studying) h = Mathf.Min(h,56);
            else h = Mathf.Max(h,Sample(atlas.Span,d)/aspect);
            h = Mathf.Lerp(h,38,settle);
            // Keep the clamped texture edges off screen on ultrawide displays.
            h = Mathf.Min(h,atlas.WidthMetres/aspect);
            float width = h * aspect;
            x = Mathf.Clamp(x,atlas.LeftEdge+width*.5f,atlas.LeftEdge+atlas.WidthMetres-width*.5f);
            if (studying)
            {
                inspect.Depth=d;
                inspect.Range=h;
            }
            // Begin above the mouth, then pass below the surface in one shot.
            float eye = Mathf.Lerp(.64f,.44f,Ease(0,36,d))+.20f*settle;
            float top = d-h*eye;
            float skyHeight = Mathf.Max(0,-top/h)*vh;
            float u0 = atlas.U(x-width*.5f), u1 = atlas.U(x+width*.5f);
            float half=atlas.Bottom*.5f;
            float seam=Mathf.Clamp((half-top)/h*vh,0,vh);
            Slice(upper,skyHeight,seam,0);
            Slice(lower,seam,vh,half);
            void Slice(RawImage im,float a,float b,float origin)
            {
                bool visible = b>a;
                if (im.gameObject.activeSelf!=visible) im.gameObject.SetActive(visible);
                if (!visible) return;
                UiKit.TopLeft(im.rectTransform,0,a,vw,b-a);
                im.uvRect=new Rect(u0,1-(top+h*b/vh-origin)/half,u1-u0,h*(b-a)/vh/half);
            }
            for(int j=0;j<ticks.Length;j++)
            {
                int m=(Mathf.CeilToInt(top/50)+j)*50;
                float offset=(m-top)/h;
                bool visible=m>0 && m<=1000 && offset>.14f && offset<.98f;
                if(ticks[j].gameObject.activeSelf!=visible) ticks[j].gameObject.SetActive(visible);
                if(!visible) continue;
                UiKit.TopLeft(ticks[j],vw-120,vh*offset-16,120,32);
                metres[j].text=m==1000?"1,000 m":m+" m";
            }
            sky.gameObject.SetActive(skyHeight>0);
            if (skyHeight>0)
            {
                // Cover the horizon with a centred crop of the 480 x 218 skyline.
                float skyWidth = Mathf.Max(vw,vh*.64f*480/218);
                float skyH = skyWidth*218/480;
                UiKit.TopLeft(sky,(vw-skyWidth)*.5f,skyHeight-skyH,skyWidth,skyH);
            }
            for (int i=0;i<depots.Length;i++)
            {
                float y = (atlas.Stations[2*i+1]-top)/h;
                float dx = (atlas.Stations[2*i]-x)/width;
                var p = depots[i];
                bool visible = y>=-.02f && y<=1.02f && Mathf.Abs(dx)<.51f;
                if (visible != p.gameObject.activeSelf) p.gameObject.SetActive(visible);
                if (!visible) continue;
                UiKit.Center(p,dx*vw,(.5f-y)*vh,0,0);
                p.localScale = Vector3.one * (.62f+.52f*(1-Ease(0,.15f,Mathf.Abs(y-eye))));
            }
            bool drilling = !studying && d>963;
            bit.gameObject.SetActive(drilling);
            float xHit = vw*(atlas.Strike.x-x)/width, yHit = vh*(.5f-(1000-top)/h);
            if (drilling)
            {
                float slide = 1-Ease(10.55f,Land,t);
                UiKit.Center(bit,xHit,yHit+132+slide*vh*.9f-8*Ease(Land,Land+.15f,t),72,264);
            }
            bool impact = t>=Land && t<Land+.68f;
            flash.gameObject.SetActive(impact);
            if (impact)
            {
                flash.sprite = MineArt.OilImpact(pressure,Mathf.Min(5,(int)((t-Land)*9)));
                UiKit.Center(flash.rectTransform,xHit,yHit,504,504);
            }
        }

        public void Print(float t)
        {
            float spacing=Mathf.Min(56f,1372f/Mathf.Max(1,crew.Length-1));
            float size=Mathf.Min(64,spacing*1.25f);
            for (int i=0;i<crew.Length;i++)
            {
                float u=(float)i/Mathf.Max(1,crew.Length-1);
                float jump = Mathf.Clamp01((t-Reveal-1.07f-(1-u)*1.15f)/.46f);
                UiKit.Center(crew[i],(i-(crew.Length-1)*.5f)*spacing,18*4*jump*(1-jump),size,size);
            }
            // Oil travels back up through the five panels. The reward stays on
            // screen at full brightness until the player chooses to move on.
            for (int j=0;j<Sections;j++)
            {
                float arrival = Reveal+(4-j)*.34f;
                float p = Ease(arrival,arrival+.63f,t);
                var section = atlas.Sections[j];
                float top = (MineArt.OilAtlas.MaxHeight-section.height)*.5f + (1-p)*24;
                UiKit.TopLeft(sheets[j],section.x+j*10,top,section.width,Header+section.height);
                var uv = paper[j].uvRect;
                lit[j].uvRect = new Rect(uv.x,0,uv.width,p);
                UiKit.TopLeft(lit[j].rectTransform,0,Header+(1-p)*section.height,section.width,p*section.height);
            }
        }
    }

    // Selecting a point on the print is also available with reduced motion.
    // Only direct input moves the camera in this mode.
    internal sealed class OilSurveyInput : MonoBehaviour, IPointerClickHandler, IBeginDragHandler,
        IDragHandler, IScrollHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public int Section = -1;
        public float Depth, Range;
        public Text Label;
        public System.Action<float> Look;
        private float start, anchor, metres;

        private float Position(PointerEventData e)
        {
            var sheet=(RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(sheet,e.position,
                e.pressEventCamera ?? e.enterEventCamera,out var p);
            return sheet.rect.yMax-p.y;
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (Section<0 || e.dragging || e.button!=PointerEventData.InputButton.Left) return;
            float h = ((RectTransform)transform).rect.height - OilAnimation.Header;
            float fraction = Mathf.Clamp01((Position(e)-OilAnimation.Header)/h);
            Look(MineArt.OilAtlas.SectionMetres*(Section+fraction));
        }

        public void OnPointerEnter(PointerEventData e) { if (Label!=null) Label.color=Theme.Amber; }
        public void OnPointerExit(PointerEventData e) { if (Label!=null) Label.color=Theme.Bone; }

        public void OnBeginDrag(PointerEventData e)
        {
            start=Position(e);
            anchor=Depth;
            metres=Range;
        }

        public void OnDrag(PointerEventData e)
        {
            if (Section<0 && e.button==PointerEventData.InputButton.Left)
                Look(anchor+(start-Position(e))*metres/((RectTransform)transform).rect.height);
        }

        public void OnScroll(PointerEventData e)
        {
            if (Section<0 && e.scrollDelta.y!=0) Look(Depth-Mathf.Sign(e.scrollDelta.y)*10);
        }
    }
}
