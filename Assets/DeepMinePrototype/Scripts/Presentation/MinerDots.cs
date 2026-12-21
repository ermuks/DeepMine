using UnityEngine;

namespace DeepMine
{
    // Steel, jade, amethyst and gold. Supply seals use the same metal ramps.
    internal static class RankMetal
    {
        internal static readonly int[] Shade={0,0,0x304565,0x154c52,0x572947,0x7f3428};
        internal static readonly int[] Mid={0,0,0x4f79a7,0x117969,0x783990,0xc57022};
        internal static readonly int[] Body={0,0,0x87adca,0x43b9a1,0xb27cd1,0xffb02d};
        internal static readonly int[] Light={0,0,0xe1f8ff,0xc3ffe0,0xffd8f0,0xfff5bf};
    }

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
                Set('t', 0x48526e); Set('v', 0x83abc7); Set('i', 0xd5f6f3);
                Set('e', 0xffd28a); Set('u', 0x874231); Set('g', 0xf39d3c);
                Set('p', 0xc85733); Set('f', 0xfffaf0);
                Set('q', 0x573345); Set('n', 0x5e6f92);
                Set('z', 0x19192f); Set('X', 0x384069);
                Set('r', id == 0 ? 0xf35838 : 0xe98537);
                for (int j = 0; j < 3; ++j) Set((char)('1' + j), Cloth[id, j]);
                for (int stars=2; stars<=5; ++stars)
                {
                    Set((char)('A'+stars),RankMetal.Shade[stars]);
                    Set((char)('G'+stars),RankMetal.Body[stars]);
                    Set((char)('M'+stars),RankMetal.Light[stars]);
                    Set((char)('S'+stars-2),RankMetal.Mid[stars]);
                }
            }
            return result;
        }

        private readonly Color32[] img, paint;
        private readonly int width, height, ox, oy;
        private readonly int stars;

        internal MinerDots(Color32[] buffer, int w, int originX, int originY, int variant,int stars=1)
        {
            img = buffer;
            width = w;
            height = buffer.Length / w;
            ox = originX;
            oy = originY;
            paint = Palette[variant];
            this.stars = Mathf.Clamp(stars,1,5);
        }

        private void Edge(int i)
        {
            if (img[i].a == 0) img[i] = paint['#'];
        }

        // Portraits have a single rim around the whole silhouette. The atlas
        // outlines each world part separately on the same dot grid.
        private void Dot(int x, int y, char colour)
        {
            x += ox;
            y += oy;
            if (x <= 0 || x >= width - 1 || y <= 0 || y >= height - 1) return;
            int i = y * width + x;
            img[i] = paint[colour switch
            {
                '-' => 'A'+stars,
                '+' => 'G'+stars,
                '*' => 'M'+stars,
                '~' => 'S'+stars-2,
                _ => colour
            }];
            if (width == Width)
            {
                Edge(i - 1); Edge(i + 1); Edge(i - width); Edge(i + width);
            }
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
            if (stars == 1)
            {
                Row(x - 4, y + 11, "ohhhhyyy");
                Row(x - 6, y + 10, "oyhwwhhyyyyo");
                Row(x - 7, y + 9, "oywhhyyyyyyyyo");
                Row(x - 7, y + 8, "ghhyyyyyyyyyog");
                Row(x - 8, y + 7, "bgoyyyyyyyyygoog");
                Row(x - 8, y + 6, "puaauuuuuuuuaaub");
                Row(x - 9, y + 5, "oyhhwwhhhyyyyyyogo");
                Row(x - 8, y + 4, "uppbooooooooppbu");
            }
            else
            {
                // Every row is centred on the same 18-dot brim. Leave the
                // feelers, the eye line and the survey lamp pivot in place.
                var shape = Shells[stars-2];
                for (int i=0;i<shape.Length;i++) Row(x-9,y+3+shape.Length-i,shape[i]);
            }
            if (back) Row(x - 2, y + 6, stars==1 ? "bhdc" : "-**-");
            else
            {
                Row(x + 1, y + 10, ".nvt");
                Row(x + 1, y + 9, "viwwt");
                Row(x + 1, y + 8, "nwfht");
                Row(x + 1, y + 7, "thhgt");
                Row(x + 1, y + 6, ".ttt");
            }
        }

        // One metal ramp per rank (- shade, ~ half-tone, + body, * glint).
        // The ridge, paired rails, diamond and gold crest read in silhouette.
        private static readonly string[][] Shells = {
            new[] {
                ".......****.......",
                "....***+++++++....",
                "...*++~++++***+...",
                "..*++~*+++++***+..",
                "..++~*++++++***~..",
                ".~++~*++++++***~-.",
                ".---*****--------.",
                "~++*****+++++++~~-",
                ".--************--."
            },
            new[] {
                ".....**....**.....",
                "....*++*..*++*....",
                "....+~++++++~+....",
                "...*+~**++++~++...",
                "..*+~*+++++~~+++..",
                "..++~++++++~~++~..",
                ".~++~++++++~~++~-.",
                ".-**-**----**-**-.",
                "+***+++++++++++~~-",
                ".-~~----++++---~-."
            },
            new[] {
                "........**........",
                "...*...*++*...*...",
                "...+*.*+~~+*.*+...",
                "..~++*+~-~~+*++~..",
                "..+**++~++~++*+~..",
                "..+*+~~++++~~++~..",
                ".~++~~++++++~~++-.",
                ".---h--yddy--h---.",
                "+**+++hhyyhh+++~~-",
                ".-~~++******++~~-."
            },
            new[] {
                "........**........",
                "....*..*++*..*....",
                "...*+*~+ff+~*+*...",
                "...~++*+pp+*++~...",
                "..z~+**++++**+~z..",
                "..zXzz~++++~zzXz..",
                ".zXXz**zzzz**zXXz.",
                ".zXz**zXXXXz**zXz.",
                ".~++*++++++++*++~.",
                "+***++zzzzzz++***+",
                ".--~~++++++++~~--."
            }
        };

        private void Face(int x, int y, bool back, bool blink, bool blank = false)
        {
            if (back)
            {
                Row(x - 7, y + 3, "smlmmssssmmmls");
                Row(x - 7, y + 2, "smlmmmmmmlmmms");
                Row(x - 6, y + 1, "smmmlmlmmmmm");
            }
            else
            {
                Row(x - 7, y + 3, blank || blink ? "smllmmmmmmmmms" : "smllmwwmmmwwms");
                Row(x - 7, y + 2, blank ? "smlmmmmmmmmmms" : "smlmmwwmmmwwms");
                Row(x - 6, y + 1, blank || blink ? "smlmmmmmmmms" : "smlmwwmmmwws");
            }
            Row(x - 5, y, "ssmmmmmmms");
        }

        private void Sole(Vector2Int foot, bool back)
        {
            Row(foot.x - 2, foot.y + 1, back ? ".ucb" : ".bcd");
            Row(foot.x - 2, foot.y, back ? "quuq" : "aubc");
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
            Row(hand.x - 1, hand.y + 1, "edc");
            Row(hand.x - 1, hand.y, "dcb");
            Row(hand.x - 1, hand.y - 1, "cuu");
        }

        private void Pack(int cx, int cy, bool back)
        {
            if (stars>1)
            {
                // Wide enamel flap remains recognisable on ladders and
                // in profile. Keep the same strap anchors as the leather pack.
                int x=cx-(back ? 3 : 8);
                Row(x,cy,     stars==5 ? "z+**+z" : "~***+~");
                Row(x,cy-1,   stars==5 ? "zX++Xz" : "+*+++~");
                Row(x,cy-2,   stars==5 ? "+*pp*+" : "-~**~-");
                Row(x,cy-3,   back ? "~+~~+~" : "~+~~+~b");
                Row(x,cy-4,   stars>=4 ? "-+**+-" : "-***~-");
                return;
            }
            if (!back)
            {
                // Let both straps reach under the jacket, even at maximum pack sway.
                Row(cx - 8, cy, ".dcba");
                Row(cx - 8, cy - 1, "cducubc");
                Row(cx - 8, cy - 2, "cbhba");
                Row(cx - 8, cy - 3, "cbubuub");
                Row(cx - 8, cy - 4, ".uuaa");
            }
            else
            {
                Row(cx - 3, cy, "cdeedc");
                Row(cx - 3, cy - 1, "cddddb");
                Row(cx - 3, cy - 2, "bahyab");
                Row(cx - 3, cy - 3, "ccuucb");
                Row(cx - 3, cy - 4, "ubbbbu");
            }
        }

        private void Bib(int cx, int cy)
        {
            Row(cx - 3, cy - 3, "123322");
            Row(cx - 3, cy - 2, "2h22h2");
            Row(cx - 3, cy - 1, "13rr31");
            Row(cx - 3, cy, "prrrrb");
            Row(cx - 2, cy + 1, "uaau");
            if (stars<=1) return;
            // The collar changes with the job. The overalls underneath
            // keep the worker's own colour after promotion.
            Row(cx-4,cy,stars==5 ? "**+pp+**" : "*++~~++*");
            Row(cx-3,cy-1,stars==5 ? "z+**+z" : "~+**+~");
            if(stars>=3) Row(cx-1,cy-2,stars==5 ? "pp" : "++");
            if(stars>=4) Row(cx-1,cy-3,"**");
        }

        // Each drawing is made once, in the joint's own axes. The return value is the
        // position of the joint pivot relative to the drawing origin, in texels.
        internal Vector2 DrawPart(RigJoint joint, bool back, bool blink, bool blankFace = false)
        {
            switch (joint)
            {
                case RigJoint.Head:
                    Face(0, 0, back, blink, blankFace);
                    return new Vector2(0, -1.6f);
                case RigJoint.Helmet:
                    Cap(0, -6, back);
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
                    break;
                case RigJoint.Pelvis:
                    Row(-3, -1, "111111");
                    Row(-3, 0, "aubhbu");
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
                    Line(Vector2Int.zero, new Vector2Int(2 * side, -2), 'p', true);
                    Row(-1, 0, "hy");
                    Row(side - 1, -1, "go");
                    return new Vector2(0, .5f);
                case RigJoint.NearForearm:
                case RigJoint.FarForearm:
                    Row(-1, 0, "32");
                    Row(-1, -1, "21");
                    Row(-1, -2, "ub");
                    break;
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
                    Row(2, 7, "iivv");
                    Row(3, 6, "nvivi");
                    Row(4, 5, "ttgnv");
                    Row(5, 4, "tntv");
                    Row(7, 3, "tnv");
                    Row(8, 2, "tv");
                    Dot(9, 1, 'i');
                    // Stagger the two-tone handle by one dot per row up to the socket.
                    for (int y = -2; y <= 4; y++)
                        Row(y, y, y < 0 ? "cu" : y == 4 ? "yb" : "dc");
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
