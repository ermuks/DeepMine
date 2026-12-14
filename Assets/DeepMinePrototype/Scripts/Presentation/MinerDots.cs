using UnityEngine;

namespace DeepMine
{
    // Pixel art shared by the static UI portrait and the world rig’s local sprites.
    internal struct MinerDots
    {
        internal const int Width = 20, Height = 28;

        // Dark, midtone, sunlit. The player has a blue bib and a red neckerchief.
        private static readonly int[,] Cloth = {
            { 0x243655, 0x2874ae, 0x5bc4e1 },
            { 0x293458, 0x4965ad, 0x80b1f0 },
            { 0x254744, 0x489054, 0xa4d354 },
            { 0x683537, 0xbe5836, 0xff9e46 },
            { 0x483161, 0x87509c, 0xd29ce0 },
            { 0x273b50, 0x428184, 0x77d9c8 },
            { 0x652d48, 0xb34568, 0xff90a0 }
        };
        private static readonly Color32[][] Palette = MakePalette();
        private static Color32[][] MakePalette()
        {
            var result = new Color32[7][];
            for (int id = 0; id < result.Length; ++id)
            {
                var c = result[id] = new Color32[128];
                void Set(char index, int rgb)
                {
                    c[index] = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                }
                Set('#', 0x23212b); Set('s', 0x332840); Set('m', 0x443856); Set('l', 0x60506b);
                Set('a', 0x633245); Set('b', 0x934435); Set('c', 0xc47742); Set('d', 0xffba63);
                Set('o', 0xec842a); Set('y', 0xffc532); Set('h', 0xffe675); Set('w', 0xfff1c9);
                Set('t', 0x42405c); Set('v', 0x7993ad); Set('i', 0xd5f6f3);
                Set('r', id == 0 ? 0xf35838 : 0xe98537);
                for (int j = 0; j < 3; ++j) Set((char)('1' + j), Cloth[id, j]);
            }
            return result;
        }

        private readonly Color32[] img, paint;
        private readonly int width, height, ox, oy;

        internal MinerDots(Color32[] buffer, int w, int originX, int originY, int variant)
        {
            img = buffer;
            width = w;
            height = buffer.Length / w;
            ox = originX;
            oy = originY;
            paint = Palette[variant];
        }

        private void Edge(int i)
        {
            if (img[i].a == 0) img[i] = paint['#'];
        }

        // The union has one rim, including on an articulated limb or a diagonal tool.
        private void Dot(int x, int y, char colour)
        {
            x += ox;
            y += oy;
            if (x <= 0 || x >= width - 1 || y <= 0 || y >= height - 1) return;
            int i = y * width + x;
            img[i] = paint[colour];
            Edge(i - 1); Edge(i + 1); Edge(i - width); Edge(i + width);
        }

        private void Row(int x, int y, string row)
        {
            for (int i = 0; i < row.Length; ++i)
                if (row[i] != '.') Dot(x + i, y, row[i]);
        }

        private void Line(Vector2Int a, Vector2Int b, char colour, bool wide = false)
        {
            int dx = b.x - a.x, dy = b.y - a.y;
            int n = Mathf.Max(1, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));
            for (int i = 0; i <= n; ++i)
            {
                int x = a.x + Mathf.RoundToInt((float)(i * dx) / n);
                int y = a.y + Mathf.RoundToInt((float)(i * dy) / n);
                Dot(x, y, colour);
                if (wide) Dot(x - 1, y, colour);
            }
        }

        private void Cap(int x, int y, bool back)
        {
            // Cap, band and brim.
            Row(x - 4, y + 11, "oyyyyyyo");
            Row(x - 6, y + 10, "oyhwhhyyyyyo");
            Row(x - 7, y + 9, "oyhhyyyyyyyyyo");
            Row(x - 7, y + 8, "oyhyyyyyyyyyyo");
            Row(x - 8, y + 7, "boooyyyyyyyyooob");
            Row(x - 8, y + 6, "obbbbbbbbbbbbbbo");
            Row(x - 9, y + 5, "oyyhhhyyyyyyyyyyyo");
            Row(x - 8, y + 4, "bbssssssssssssbb");
            if (back) Row(x - 2, y + 6, "chhc");
            else
            {
                Row(x + 1, y + 10, ".aaa");
                Row(x + 1, y + 9, "awwwa");
                Row(x + 1, y + 8, "awwwa");
                Row(x + 1, y + 7, "ahwwa");
                Row(x + 1, y + 6, ".aaa");
            }
        }

        private void Face(int x, int y, bool back, bool blink)
        {
            if (back)
            {
                Row(x - 7, y + 3, "smlllmmmmmmmms");
                Row(x - 7, y + 2, "smllmmmmmmmmms");
                Row(x - 6, y + 1, "smmmmmmmmmms");
            }
            else
            {
                Row(x - 7, y + 3, blink ? "smlllmmmmmmmms" : "smllmwwmmmwwms");
                Row(x - 7, y + 2, "smlmmwwmmmwwms");
                Row(x - 6, y + 1, blink ? "smmmmmmmmmms" : "smmmwwmmmwws");
            }
            Row(x - 5, y, "ssmmmmmmms");
        }

        private void Sole(Vector2Int foot, bool back)
        {
            Row(foot.x - 2, foot.y + 1, back ? ".bbb" : ".bdc");
            Row(foot.x - 2, foot.y, "abbb");
        }

        private void Arm(Vector2Int shoulder, Vector2Int elbow, Vector2Int hand)
        {
            Line(shoulder, elbow, 'o', true);
            Row(shoulder.x - 1, shoulder.y, "hy");
            Line(elbow, hand, '1', true);
            Row(elbow.x - 1, elbow.y, "11");
        }

        private void Glove(Vector2Int hand)
        {
            Row(hand.x - 1, hand.y + 1, "dcb");
            Row(hand.x - 1, hand.y, "cca");
            Row(hand.x - 1, hand.y - 1, "baa");
        }

        private void Pack(int cx, int cy, bool back)
        {
            if (!back)
            {
                Row(cx - 8, cy, "ccaa");
                Row(cx - 8, cy - 1, "dcaa");
                Row(cx - 8, cy - 2, "byaa");
                Row(cx - 8, cy - 3, "bcaa");
                Row(cx - 8, cy - 4, "aaaa");
                Line(new Vector2Int(cx - 6, cy), new Vector2Int(cx - 6, cy - 3), 's');
            }
            else
            {
                Row(cx - 3, cy, "cddddc");
                Row(cx - 3, cy - 1, "bccccb");
                Row(cx - 3, cy - 2, "bahhab");
                Row(cx - 3, cy - 3, "bccccb");
                Row(cx - 3, cy - 4, "bbbbbb");
            }
        }

        private void Bib(int cx, int cy)
        {
            Row(cx - 3, cy - 3, "122222");
            Row(cx - 3, cy - 2, "1h33h2");
            Row(cx - 3, cy - 1, "13oo31");
            Row(cx - 3, cy, "brrrrb");
            Row(cx - 2, cy + 1, "aaaa");
        }

        // Adjacent pieces overlap here. A second outline would hide the eyes, scarf or belt.
        private void ClearSeam(int x, int y, int count)
        {
            System.Array.Clear(img, (oy + y) * width + ox + x, count);
        }

        // Each drawing is made once, in the joint's own axes. The return value is the
        // position of the joint pivot relative to the drawing origin, in texels.
        internal Vector2 DrawPart(RigJoint joint, bool back, bool blink)
        {
            switch (joint)
            {
                case RigJoint.Head:
                    Face(0, 0, back, blink);
                    ClearSeam(-3, -1, 6);
                    return new Vector2(0, -1.6f);
                case RigJoint.Helmet:
                    Cap(0, -6, back);
                    ClearSeam(-6, -3, 12);
                    break;
                case RigJoint.AntennaFar:
                    int bend = back ? -1 : 1;
                    Line(Vector2Int.zero, new Vector2Int(bend, 3), 'a');
                    Row(bend, 4, "bc");
                    return new Vector2(.5f, .2f);
                case RigJoint.AntennaNear:
                    Line(Vector2Int.zero, new Vector2Int(2, 3), 'a');
                    Row(2, 3, "cb");
                    return new Vector2(.1f, .2f);
                case RigJoint.Backpack:
                    Pack(back ? 0 : 4, 1, back);
                    break;
                case RigJoint.Torso:
                    Bib(0, 5);
                    Row(-3, 1, "122222");
                    ClearSeam(-3, 0, 6);
                    break;
                case RigJoint.Pelvis:
                    Row(-3, -1, "111111");
                    Row(-3, 0, "aaahba");
                    break;
                case RigJoint.Neck:
                    // Tuck the neck under the chin so a fractional turn cannot expose sky.
                    Row(-3, 0, "aaaaaa");
                    Row(-3, 1, "ssssss");
                    Row(-3, 2, "ssssss");
                    break;
                case RigJoint.FarUpperArm:
                case RigJoint.NearUpperArm:
                    int side = joint == RigJoint.NearUpperArm ? 1 : -1;
                    Line(Vector2Int.zero, new Vector2Int(2 * side, -2), 'o', true);
                    Row(-1, 0, "hy");
                    return new Vector2(0, .5f);
                case RigJoint.NearForearm:
                case RigJoint.FarForearm:
                case RigJoint.NearUpperLeg:
                case RigJoint.FarUpperLeg:
                case RigJoint.NearLowerLeg:
                case RigJoint.FarLowerLeg:
                    Row(-1, 0, "11");
                    Row(-1, -1, "11");
                    break;
                case RigJoint.FarBoot:
                case RigJoint.NearBoot:
                    Sole(Vector2Int.zero, back);
                    return new Vector2(joint == RigJoint.NearBoot ? -.45f : .45f, .2f);
                case RigJoint.FarHand:
                case RigJoint.NearHand:
                    Glove(Vector2Int.zero);
                    return new Vector2(.5f, .5f);
                case RigJoint.Pickaxe:
                    // Grip at the hand. Align the centre of the final blade texel with
                    // the same local tip the mining solver uses for every angle.
                    Line(new Vector2Int(-2, -2), Vector2Int.zero, 'b');
                    Line(Vector2Int.zero, new Vector2Int(5, 5), 'd');
                    Row(2, 7, "iiv");
                    Row(3, 6, "tviv");
                    Row(4, 5, "ttviv");
                    Row(6, 4, "tvv");
                    Row(7, 3, "tv");
                    Row(8, 2, "vv");
                    Dot(9, 1, 'i');
                    return new Vector2(9.5f, 1.5f) - CharacterVisualRig.ToolTip * MinerPartAtlas.Ppu;
            }
            return Vector2.zero;
        }

        internal void DrawPortrait()
        {
            Vector2Int near = new Vector2Int(4, 5), far = new Vector2Int(-5, 5);
            Line(new Vector2Int(-3, 1), new Vector2Int(-2, 4), '1', true);
            Sole(new Vector2Int(-3, 1), false);
            Line(new Vector2Int(3, 1), new Vector2Int(3, 4), '1', true);
            Sole(new Vector2Int(3, 1), false);
            Pack(0, 9, false);
            Arm(new Vector2Int(-4, 9), new Vector2Int(-5, 7), far);
            Arm(new Vector2Int(4, 9), new Vector2Int(4, 7), near);
            Line(new Vector2Int(0, 4), new Vector2Int(0, 11), '1', true);
            Row(-3, 3, "111111");
            Row(-3, 4, "aaahba");
            Row(-3, 5, "122222");
            Bib(0, 9);
            Line(new Vector2Int(-4, 22), new Vector2Int(-3, 25), 'a');
            Row(-3, 26, "bc");
            Line(new Vector2Int(3, 22), new Vector2Int(5, 25), 'a');
            Row(5, 25, "cb");
            Cap(0, 11, false);
            Face(0, 11, false, false);
            Glove(far);
            Glove(near);
        }
    }
}
