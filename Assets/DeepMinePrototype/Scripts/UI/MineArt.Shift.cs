using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    internal static partial class MineArt
    {
        // The same two steps, dark underside and copper lip as the title sign.
        // Compact controls use two screen pixels per dot at 1080p. A sliced
        // centre keeps all corners the same weight regardless of label width.
        private enum Enamel { Plate, Objective, Key, Slot }
        private static readonly Sprite[] enamels = new Sprite[(int)Enamel.Slot+1];
        private static Sprite emblem, channel, enamelFill;

        private static Sprite EnamelFace(Enamel type)
        {
            int i = (int)type;
            if (enamels[i] != null) return enamels[i];
            var g = new Grid(18,18);
            bool plate = type == Enamel.Plate || type == Enamel.Objective;
            bool goldFace = type == Enamel.Key;
            bool bright = type == Enamel.Objective;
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

        internal static Image ShiftPlate(Transform parent,bool brass=false)
        {
            var im = Layer(parent,EnamelFace(brass ? Enamel.Objective : Enamel.Plate),Color.white);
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
        private enum ActionSurface { Ivory, Primary, Option, Selected, Coral, Off, OffSelected }
        private static readonly Sprite[,] actions = new Sprite[(int)ActionSurface.OffSelected+1,3];
        internal const int OptionFace = 0xc8c8c8;
        internal const int OptionHover = 0xe3e3e3;
        internal const int OptionLip = 0xffffff;
        internal const int OptionShadow = 0x686868;
        internal const int SelectedFace = 0xffc043;
        internal const int DisabledFace = 0x383838;
        internal const int CommandFace = 0xe8e4de;
        internal const int PrimaryFace = 0xfff1db;

        private static ActionSurface SurfaceFor(bool? selected, bool enabled, ButtonKind kind)
        {
            if (!enabled) return selected == true ? ActionSurface.OffSelected : ActionSurface.Off;
            if (selected.HasValue) return selected.Value ? ActionSurface.Selected : ActionSurface.Option;
            if (kind == ButtonKind.Danger || kind == ButtonKind.DangerFill) return ActionSurface.Coral;
            return UiKit.UiButton.BoldKind(kind) ? ActionSurface.Primary : ActionSurface.Ivory;
        }

        internal static Sprite ActionFace(bool? selected, bool enabled = true)
            => ActionFace(SurfaceFor(selected, enabled, ButtonKind.Secondary), false, false);

        internal static Sprite ActionFace(UiKit.UiButton b, bool over, bool down)
            => ActionFace(SurfaceFor(b.Selection, b.Interactable, b.Kind), over, down);

        private static Sprite ActionFace(ActionSurface type, bool over, bool down)
        {
            bool off = type == ActionSurface.Off || type == ActionSurface.OffSelected;
            int state = off ? 0 : down ? 2 : over ? 1 : 0;
            var cached = actions[(int)type,state];
            if (cached != null) return cached;
            // Selection, availability and feedback share no implicit hue shifts.
            int field, rim, bevel;
            switch(type)
            {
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
                    bool primary = type == ActionSurface.Primary;
                    field = down ? 0xd7cabc : over ? 0xfffefc : primary ? PrimaryFace : CommandFace;
                    rim = 0xfffdf4;
                    bevel = primary ? 0xb7875f : 0x897f82;
                    break;
            }
            var g = new Grid(18,18);
            for (int y=0; y<18; ++y)
            {
                int cut = Mathf.Max(0,2-Mathf.Min(y,17-y));
                g.Box(cut,y,18-2*cut,1,off ? 0x1e1e1e : 0x150f20);
                if (y==0 || y>15) continue;
                g.Box(cut+1,y,16-2*cut,1,y==1 ? (state==2 ? bevel : rim) : y==15 ? bevel : field);
                if (y>=2 && y<15)
                {
                    g.Dot(1,y,state==2 ? bevel : rim);
                    g.Dot(16,y,state==1 ? rim : bevel);
                }
            }
            if (type == ActionSurface.Selected || type == ActionSurface.OffSelected)
            {
                // Inset brackets stay in the non-stretching margins of the slice.
                int mark = off ? 0xa5a5a5 : 0x623420;
                g.Box(3,14,12,1,mark);
                g.Box(2,12,1,3,mark);
                g.Box(15,12,1,3,mark);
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
