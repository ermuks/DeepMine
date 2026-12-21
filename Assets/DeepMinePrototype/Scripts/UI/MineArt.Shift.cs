using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    internal static partial class MineArt
    {
        // The same two steps, dark underside and copper lip as the title sign.
        // Compact controls use two screen pixels per dot at 1080p. A sliced
        // centre keeps all corners the same weight regardless of label width.
        private enum Enamel { Plate, Objective, Window, Key, Slot }
        private static readonly Sprite[] enamels = new Sprite[(int)Enamel.Slot+1];
        private static Sprite emblem, channel, enamelFill;

        private static Sprite EnamelFace(Enamel type)
        {
            int i = (int)type;
            if (enamels[i] != null) return enamels[i];
            if (type == Enamel.Window) return enamels[i] = WindowFace();
            var g = new Grid(18,18);
            bool bright = type == Enamel.Objective;
            bool plate = type == Enamel.Plate || bright;
            bool goldFace = type == Enamel.Key;
            bool inset = type == Enamel.Slot;
            int face = goldFace ? 0xffbf49 : inset ? 0x211627 : 0x2b1d30;
            int lip = goldFace ? 0xffed9a : bright ? 0xffc65b : 0x91513e;
            for (int y=0; y<18; ++y)
            {
                int edge = Mathf.Max(0,(plate ? 3 : 2)-Mathf.Min(y,17-y));
                g.Box(edge,y,18-2*edge,1,0x150f20);
                if (y<1 || y>15) continue;
                int color = y==1 ? lip : y==15 ? (goldFace ? 0xb75c27 : 0x422438) : face;
                if (inset) color = y<3 ? 0x150f20 : y==15 ? 0x754735 : face;
                if (goldFace && y>=10 && y<=14) color = 0xffae37;
                g.Box(edge+1,y,16-edge*2,1,color);
                if (y>=2 && y<=14 && !inset)
                {
                    g.Dot(edge+1,y,goldFace ? 0xffde72 : 0x4c2b38);
                    g.Dot(16-edge,y,goldFace ? 0xde752b : 0x341c2f);
                }
            }
            if (!inset)
            {
                g.Box(4,1,3,1,goldFace ? 0xfff6c1 : bright ? 0xffe59e : 0xc07b50);
                g.Box(12,1,2,1,goldFace ? 0xffdf7e : bright ? 0xec963b : 0xa56241);
            }
            return enamels[i] = g.Sprite("Shift "+type,7);
        }

        // A separate nine-slice for the outer window. The dark keyline survives a
        // bright scene, the two brass pixels survive a dark one. No texture under text.
        private static Sprite WindowFace()
        {
            const int n = 26, ink = 0x100f1b, copper = 0xe2a96b;
            var g = new Grid(n,n);
            for (int y=0; y<n; ++y)
            for (int x=0; x<n; ++x)
            {
                int dx = Mathf.Min(x,n-1-x), dy = Mathf.Min(y,n-1-y);
                if (dx+dy<5) continue;
                // Continue each band around the diagonal cuts at all four corners.
                int edge = Mathf.Min(Mathf.Min(dx,dy),(dx+dy-4)/2);
                bool lit = dx < dy ? x < n/2 : y < n/2;
                int color = edge switch
                {
                    0 => ink,
                    1 => lit ? 0xffe7ad : copper,
                    2 => lit ? 0xf9c67b : 0xc98f5d,
                    3 => 0x482b30,
                    4 => lit ? 0x526685 : 0x192136,
                    _ => 0x293a56
                };
                g.Dot(x,y,color);
            }
            // Pairs of short, fixed highlights at the joins in the metalwork.
            foreach (int i in new[]{6,17})
            {
                g.Box(i,1,3,1,0xfff5d4);
                g.Box(i,n-2,3,1,0xffce83);
                g.Box(1,i,1,3,0xffedb0);
                g.Box(n-2,i,1,3,0xffce83);
            }
            return g.Sprite("Shift Window",12);
        }

        internal static Image WindowPlate(Transform parent, float headingHeight = 0)
        {
            UiKit.Shadow(parent);
            Image plate = Plate(parent, Enamel.Window);
            if (headingHeight > 0)
            {
                // Title and controls share a flat inset, not another raised button.
                var band = UiKit.Flat("Window heading", parent, Paint(0x19243b));
                band.raycastTarget = false;
                UiKit.TopStrip(band.rectTransform,10,10,10,headingHeight-10);
                var line = UiKit.Flat("Seam", band.transform, Paint(0x607594));
                line.raycastTarget = false;
                UiKit.BottomStrip(line.rectTransform,0,0,0,2);
            }
            return plate;
        }

        internal static Image ShiftPlate(Transform parent,bool brass=false)
            => Plate(parent, brass ? Enamel.Objective : Enamel.Plate);

        private static Image Plate(Transform parent, Enamel type)
        {
            var im = Layer(parent,EnamelFace(type),Color.white);
            im.pixelsPerUnitMultiplier = .5f;
            return im;
        }

        internal static Image ShiftInset(Transform parent)
        {
            var im = Layer(parent,EnamelFace(Enamel.Slot),Color.white);
            im.pixelsPerUnitMultiplier = .5f;
            return im;
        }

        internal static Image ShiftKey(Transform parent,string label,float width)
        {
            var cap = Layer(parent,EnamelFace(Enamel.Key),Color.white);
            cap.pixelsPerUnitMultiplier = .5f;
            UiKit.Center(cap.rectTransform,0,0,width,34);
            var ink = UiKit.Line(cap.transform,label,20,Ink,TextAnchor.MiddleCenter);
            UiKit.Stretch(ink.rectTransform,0,2,0,0);
            return cap;
        }

        internal static Image ShiftEmblem(Transform parent,Sprite icon)
        {
            if (emblem == null)
            {
                var g = new Grid(22,22);
                for (int y=0; y<22; ++y)
                {
                    int cut = Mathf.Max(0,5-Mathf.Min(y,21-y));
                    g.Box(cut,y,22-2*cut,1,0x1a1021);
                    if (y>0 && y<20) g.Box(cut+1,y,20-2*cut,1,y<10 ? 0xffce68 : 0xb45b2e);
                    if (y>1 && y<19) g.Box(cut+2,y,18-2*cut,1,y<5 ? 0x1c1224 : 0x422436);
                }
                g.Box(6,1,5,1,0xffeeaa);
                emblem = g.Sprite("Pit emblem",0);
            }
            var back = UiKit.Icon(parent,emblem,44,Color.white);
            var mark = UiKit.Icon(back.transform,icon,32,Color.white);
            UiKit.Center(mark.rectTransform,0,1,32,32);
            return back;
        }

        internal static void ShiftGauge(UiKit.Bar gauge)
        {
            if (channel == null)
            {
                var g = new Grid(8,8);
                g.Box(0,0,8,8,0x140e1c);
                g.Box(1,1,6,6,0x563948);
                g.Box(1,1,6,2,0x382532);
                channel = g.Sprite("Recessed track",3);
                g = new Grid(8,8);
                g.Box(0,0,8,8,0xffffff);
                g.Box(0,0,8,1,0xffefd9);
                g.Box(0,6,8,2,0xd6ac9c);
                g.Box(0,7,8,1,0x75494b);
                enamelFill = g.Sprite("Level",3);
            }
            UiKit.BarRect(gauge).GetComponent<Image>().sprite = channel;
            gauge.FillImage.sprite = enamelFill;
        }

        // The centre never stretches the highlights into the label. All the
        // controls in a state share a single point-filtered, sliced face.
        // A command has no selection state. A choice retains its selection
        // marker even when an independent availability rule disables input.
        private enum ActionSurface { Neutral, Primary, Paper, Price, Option, Selected, Card, SelectedCard, Warning, Coral, Off, OffSelected }
        private static readonly Sprite[,] actions = new Sprite[(int)ActionSurface.OffSelected+1,3];
        internal const int OptionFace = 0xc8c8c8;
        internal const int OptionHover = 0xe3e3e3;
        internal const int OptionLip = 0xffffff;
        internal const int OptionShadow = 0x686868;
        internal const int SelectedFace = 0xffc043;
        internal const int DisabledFace = 0x383838;

        private static Sprite cardCheck;
        internal static Sprite CardCheck()
        {
            if (cardCheck != null) return cardCheck;
            var g = new Grid(12,12);
            for (int y=0; y<12; ++y)
            {
                int cut = Mathf.Max(0,2-Mathf.Min(y,11-y));
                g.Box(cut,y,12-cut*2,1,0x100f1b);
                if (y>0 && y<11) g.Box(cut+1,y,10-cut*2,1,0x241b30);
            }
            // Keep two clear pixels between the tick and the rail even at 720p.
            g.Line(2,5,4,7,0xfff5cf,2);
            g.Line(4,7,8,3,0xfff5cf,2);
            return cardCheck = g.Sprite("Card check",0);
        }

        private static ActionSurface SurfaceFor(bool? selected, bool enabled, ButtonKind kind)
        {
            if (!enabled) return selected == true ? ActionSurface.OffSelected : ActionSurface.Off;
            if (selected.HasValue) return selected.Value ? ActionSurface.Selected : ActionSurface.Option;
            if (kind == ButtonKind.DangerFill) return ActionSurface.Coral;
            if (kind == ButtonKind.Danger) return ActionSurface.Warning;
            if (kind == ButtonKind.Buy) return ActionSurface.Price;
            if (kind == ButtonKind.PaperAction) return ActionSurface.Paper;
            return UiKit.UiButton.BoldKind(kind) ? ActionSurface.Primary : ActionSurface.Neutral;
        }

        internal static Sprite ActionFace(bool? selected, bool enabled = true, ButtonKind kind = ButtonKind.Secondary)
            => ActionFace(SurfaceFor(selected, enabled, kind), false, false);

        internal static Sprite ActionFace(UiKit.UiButton b, bool over, bool down)
        {
            var surface = b.IsListCard && b.Interactable
                ? (b.Selected ? ActionSurface.SelectedCard : ActionSurface.Card)
                : SurfaceFor(b.Selection, b.Interactable, b.Kind);
            return ActionFace(surface, over, down);
        }

        private static Sprite ActionFace(ActionSurface type, bool over, bool down)
        {
            bool off = type == ActionSurface.Off || type == ActionSurface.OffSelected;
            int state = off ? 0 : down ? 2 : over ? 1 : 0;
            var cached = actions[(int)type,state];
            if (cached != null) return cached;
            bool primary = type == ActionSurface.Primary || type == ActionSurface.Paper;
            int field, rim, bevel;
            switch(type)
            {
                case ActionSurface.Primary:
                case ActionSurface.Paper:
                    // Luminous on the dark window, deeper blue against pale paper.
                    field = type == ActionSurface.Paper
                        ? (down ? 0x55abf0 : over ? 0x6fc4ff : 0x5bb3f4)
                        : (down ? 0x67d6ff : over ? 0xb1faff : 0x7ff0ff);
                    rim = 0xd9fbff;
                    bevel = 0x23577f;
                    break;
                case ActionSurface.Price:
                    // Repeated prices form one quiet column until pointed at.
                    field = down ? 0x67b2dc : over ? 0x9fe9ff : 0x7dc6e2;
                    rim = 0xe1f4ff;
                    bevel = 0x49607b;
                    break;
                case ActionSurface.Card:
                    field = down ? 0x9ca8b6 : over ? 0xc0d2df : 0xa3afbd;
                    rim = 0xe6eff7;
                    bevel = 0x57647d;
                    break;
                case ActionSurface.SelectedCard:
                    field = down ? 0xc8a467 : over ? 0xeccc94 : 0xceae76;
                    rim = 0xffefbc;
                    bevel = 0x8e4d26;
                    break;
                case ActionSurface.Warning:
                    // Entry to a confirmation. Reserve solid coral for committing it.
                    field = down ? 0xbc979a : over ? 0xe6b9b2 : 0xc4a4a5;
                    rim = 0xffded2;
                    bevel = 0x995352;
                    break;
                case ActionSurface.Selected:
                    field = down ? 0xe6a439 : over ? 0xffda7a : SelectedFace;
                    rim = 0xffeca4;
                    bevel = 0xa65b25;
                    break;
                case ActionSurface.Option:
                    field = down ? 0xb2b2b2 : over ? OptionHover : OptionFace;
                    rim = OptionLip;
                    bevel = OptionShadow;
                    break;
                case ActionSurface.Coral:
                    field = down ? 0xed928b : over ? 0xffc8b6 : 0xffa59b;
                    rim = 0xffded2;
                    bevel = 0xb24d52;
                    break;
                case ActionSurface.Off:
                case ActionSurface.OffSelected:
                    field = DisabledFace;
                    // Reverse the edge lighting for a recessed, inactive face.
                    rim = 0x252525;
                    bevel = 0x666666;
                    break;
                default:
                    field = down ? 0xa4a1ae : over ? 0xb8b5c1 : 0xa6a3ad;
                    rim = 0xe1dfe6;
                    bevel = 0x615a70;
                    break;
            }
            var g = new Grid(18,18);
            for (int y=0; y<18; ++y)
            {
                int cut = Mathf.Max(0,2-Mathf.Min(y,17-y));
                // Solid outer edge on hover, including the sides of tall cards.
                // Disabled controls never pick up the hover frame.
                g.Box(cut,y,18-2*cut,1,off ? 0x1e1e1e : state==1 ? 0xfff8d7 : 0x150f20);
                if (y==0 || y>15) continue;
                g.Box(cut+1,y,16-2*cut,1,y==1 ? (state==2 ? bevel : rim) : y==15 ? bevel : field);
                if (y>=2 && y<15)
                {
                    g.Dot(1,y,state==2 ? bevel : rim);
                    g.Dot(16,y,state==1 ? rim : bevel);
                }
            }
            // Only draw in the fixed corners of the nine-slice. A command
            // has paired brackets, a selection has a continuous underline.
            if (primary || (over && !off && !down))
            {
                int mark = primary ? 0x143856 : 0x39273c;
                for (int i=0; i<5; i++)
                {
                    g.Dot(2+i,2,mark);
                    g.Dot(15-i,2,mark);
                    g.Dot(2,2+i,mark);
                    g.Dot(15,2+i,mark);
                    if (!primary) continue;
                    g.Dot(2+i,14,mark);
                    g.Dot(15-i,14,mark);
                    g.Dot(2,14-i,mark);
                    g.Dot(15,14-i,mark);
                }
                if (primary && !down)
                {
                    for (int i=3; i<=5; ++i)
                    {
                        g.Dot(i,3,mark);
                        g.Dot(17-i,3,mark);
                        g.Dot(i,13,mark);
                        g.Dot(17-i,13,mark);
                    }
                }
            }
            if (type == ActionSurface.SelectedCard)
            {
                // Recessed gold rails. The ink channel remains visible in greyscale.
                const int groove = 0x432635;
                g.Box(2,2,14,13,groove);
                g.Box(3,3,12,10,field);
                g.Box(1,3,2,11,0xffcf49);
                g.Box(15,3,2,11,0xffcf49);
                g.Box(3,5,1,7,groove);
                g.Box(14,5,1,7,groove);
                g.Box(4,14,10,1,0xffd862);
            }
            if (type == ActionSurface.Selected || type == ActionSurface.OffSelected)
            {
                // Inset brackets stay in the non-stretching margins of the slice.
                int mark = off ? 0xa5a5a5 : 0x4b241e;
                g.Box(3,13,12,2,mark);
                g.Box(2,11,1,4,mark);
                g.Box(15,11,1,4,mark);
            }
            if (!off && !down)
            {
                g.Box(3,1,3,1,0xffffff);
                g.Dot(6,1,field);
            }
            return actions[(int)type,state] = g.Sprite("Action "+type+" "+state,7);
        }

        internal static void ShiftButton(UiKit.UiButton b, bool flat=false)
        {
            b.Bg.pixelsPerUnitMultiplier = flat ? .65f : .5f;
            b.Apply();
        }
    }
}
