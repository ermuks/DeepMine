using UnityEngine;

namespace DeepMine
{
    // Coordinates count from the soles, right-facing. Only the swing needs a larger canvas.
    // The helmet and boots never rotate through fractional pixels.
    internal struct MinerDots
    {
        internal const int Width = 20, Height = 28;
        internal struct Pose
        {
            internal Vector2Int Head, Hip, NearFoot, FarFoot, NearHand, FarHand, NearElbow, FarElbow;
            internal Vector2Int Socket, Corner, Tip;
            internal bool Back, Tool, Behind, Blink;
            internal int Sway;

            internal bool Same(in Pose p)
            {
                return Head == p.Head && Hip == p.Hip && NearFoot == p.NearFoot && FarFoot == p.FarFoot &&
                       NearHand == p.NearHand && FarHand == p.FarHand && NearElbow == p.NearElbow &&
                       FarElbow == p.FarElbow && Socket == p.Socket && Corner == p.Corner && Tip == p.Tip &&
                       Back == p.Back && Tool == p.Tool && Behind == p.Behind && Blink == p.Blink && Sway == p.Sway;
            }
        }

        internal static readonly Pose Standing = new Pose {
            Head = new Vector2Int(0, 11), Hip = new Vector2Int(0, 4),
            NearFoot = new Vector2Int(3, 1), FarFoot = new Vector2Int(-3, 1),
            NearHand = new Vector2Int(4, 5), FarHand = new Vector2Int(-5, 5),
            NearElbow = new Vector2Int(4, 7), FarElbow = new Vector2Int(-5, 7)
        };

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

        private void Head(in Pose p)
        {
            int x = p.Head.x, y = p.Head.y;
            // The two antennae have different bends and a single copper glint at each tip.
            int bend = p.Back ? -1 : 1;
            Line(new Vector2Int(x - 4, y + 11), new Vector2Int(x - 4 + bend + p.Sway, y + 14), 'a');
            Row(x - 4 + bend + p.Sway, y + 15, "bc");
            Line(new Vector2Int(x + 3, y + 11), new Vector2Int(x + 5 + p.Sway, y + 14), 'a');
            Row(x + 5 + p.Sway, y + 14, "cb");
            // Cap, band and brim.
            Row(x - 4, y + 11, "oyyyyyyo");
            Row(x - 6, y + 10, "oyhwhhyyyyyo");
            Row(x - 7, y + 9, "oyhhyyyyyyyyyo");
            Row(x - 7, y + 8, "oyhyyyyyyyyyyo");
            Row(x - 8, y + 7, "boooyyyyyyyyooob");
            Row(x - 8, y + 6, "obbbbbbbbbbbbbbo");
            Row(x - 9, y + 5, "oyyhhhyyyyyyyyyyyo");
            Row(x - 8, y + 4, "bbssssssssssssbb");
            if (p.Back)
            {
                Row(x - 2, y + 6, "chhc");
                Row(x - 7, y + 3, "smlllmmmmmmmms");
                Row(x - 7, y + 2, "smllmmmmmmmmms");
                Row(x - 6, y + 1, "smmmmmmmmmms");
            }
            else
            {
                Row(x + 1, y + 10, ".aaa");
                Row(x + 1, y + 9, "awwwa");
                Row(x + 1, y + 8, "awwwa");
                Row(x + 1, y + 7, "ahwwa");
                Row(x + 1, y + 6, ".aaa");
                Row(x - 7, y + 3, p.Blink ? "smlllmmmmmmmms" : "smllmwwmmmwwms");
                Row(x - 7, y + 2, "smlmmwwmmmwwms");
                Row(x - 6, y + 1, p.Blink ? "smmmmmmmmmms" : "smmmwwmmmwws");
            }
            Row(x - 5, y, "ssmmmmmmms");
        }

        private void Boot(Vector2Int foot, Vector2Int hip, bool back)
        {
            Line(foot, hip, '1', true);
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

        private void Pick(in Pose p)
        {
            Vector2Int grip = p.NearHand;
            Vector2Int tail = new Vector2Int(Mathf.RoundToInt((grip.x - p.Socket.x) * .36f),
                Mathf.RoundToInt((grip.y - p.Socket.y) * .36f));
            Line(grip + tail, grip, 'b');
            Line(grip, p.Socket, 'd');
            Vector2Int ridge = new Vector2Int((p.Tip.x + p.Corner.x + 2 * p.Socket.x) / 4,
                (p.Tip.y + p.Corner.y + 2 * p.Socket.y) / 4);
            Vector2Int high = p.Socket + new Vector2Int(Mathf.Clamp(p.Socket.x - grip.x, -1, 1),
                Mathf.Clamp(p.Socket.y - grip.y, -1, 1));
            Line(p.Corner, ridge, 't');
            Line(ridge, p.Tip, 'v');
            Line(p.Socket, high, 'v');
            Line(p.Corner, high, 'i');
            Line(high, p.Tip, 'v');
            Dot(high.x, high.y, 'i');
            Dot(p.Socket.x, p.Socket.y, 't');
            Dot(p.Tip.x, p.Tip.y, 'i');
        }

        internal void Draw(in Pose p)
        {
            int x = p.Hip.x, y = p.Hip.y;
            int cx = (p.Hip.x + p.Head.x) / 2, cy = p.Head.y - 2;
            Vector2Int near = new Vector2Int(cx + 4, cy);
            Vector2Int far = new Vector2Int(cx - 4, cy);
            if (p.Tool && p.Behind) Pick(p);
            Boot(p.FarFoot, new Vector2Int(x - 2, y), p.Back);
            Boot(p.NearFoot, new Vector2Int(x + 3, y), p.Back);
            if (!p.Back)
            {
                Row(cx - 8, cy, "ccaa");
                Row(cx - 8, cy - 1, "dcaa");
                Row(cx - 8, cy - 2, "byaa");
                Row(cx - 8, cy - 3, "bcaa");
                Row(cx - 8, cy - 4, "aaaa");
                Line(new Vector2Int(cx - 6, cy), new Vector2Int(cx - 6, cy - 3), 's');
            }
            Arm(far, p.FarElbow, p.FarHand);
            Arm(near, p.NearElbow, p.NearHand);
            if (p.Back || p.Behind) { Glove(p.FarHand); Glove(p.NearHand); }
            Line(p.Hip, p.Head, '1', true);
            Row(x - 3, y - 1, "111111");
            Row(x - 3, y, "aaahba");
            for (int py = y + 1; py < cy - 3; ++py) Row(x - 3, py, "122222");
            Row(cx - 3, cy - 3, "122222");
            Row(cx - 3, cy - 2, "1h33h2");
            Row(cx - 3, cy - 1, "13oo31");
            Row(cx - 3, cy, "brrrrb");
            Row(cx - 2, cy + 1, "aaaa");
            if (p.Back)
            {
                Row(cx - 3, cy, "cddddc");
                Row(cx - 3, cy - 1, "bccccb");
                Row(cx - 3, cy - 2, "bahhab");
                Row(cx - 3, cy - 3, "bccccb");
                Row(cx - 3, cy - 4, "bbbbbb");
            }
            Head(p);
            if (p.Tool && !p.Behind) Pick(p);
            if (!p.Back && !p.Behind)
            {
                Glove(p.FarHand);
                Glove(p.NearHand);
            }
        }
    }
}
