using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static readonly Sprite[] oilBits = new Sprite[2];
        private static readonly Sprite[] oilImpacts = new Sprite[12];

        // The feed pipe meets the top edge. The two central pixels of the last
        // row are the contact point, so the bit can be pinned to the real find.
        internal static Sprite OilBit(bool pressure)
        {
            int i = pressure ? 1 : 0;
            if (oilBits[i] != null) return oilBits[i];
            var g = new Grid(30, 110);
            const int ink = 0x151326, shadow = 0x38334e, steel = 0x677495, rim = 0xbbd4dc;
            const int bronze = 0x84412a, copper = 0xd67733, gold = 0xffb644, glint = 0xffee9d;
            int lamp = pressure ? 0x36dfde : 0xffad21, hot = pressure ? 0xc6ffef : 0xfffcbf;

            void Clamp(int y, int x)
            {
                int width = 30 - 2 * x;
                g.Box(x, y + 1, width, 6, ink);
                g.Box(x + 1, y, width - 2, 8, ink);
                g.Box(x + 1, y + 1, width - 2, 5, bronze);
                g.Box(x + 2, y + 1, width - 5, 4, copper);
                g.Box(x + 3, y + 1, width / 2, 4, gold);
                g.Box(x + 2, y + 1, width - 4, 1, glint);
                g.Box(x + 5, y + 1, 2, 4, glint);
                for (int u = x + 2; u <= 25 - x; u += width - 7)
                {
                    g.Box(u, y + 3, 3, 3, bronze);
                    g.Box(u, y + 3, 2, 2, shadow);
                    g.Dot(u, y + 3, rim);
                }
            }

            g.Box(8, 0, 14, 54, ink);
            g.Box(9, 0, 12, 54, shadow);
            g.Box(10, 0, 6, 54, steel);
            g.Box(11, 0, 2, 54, rim);
            g.Box(19, 0, 1, 54, steel);
            Clamp(12, 5);
            g.Box(9, 20, 12, 2, shadow);
            g.Box(4, 46, 22, 32, ink);
            g.Box(5, 47, 20, 30, steel);
            g.Box(6, 47, 2, 30, rim);
            g.Box(20, 47, 4, 30, shadow);
            g.Box(9, 51, 12, 20, ink);
            for (int y = 54; y <= 64; y += 5)
            {
                g.Box(11, y, 8, 3, lamp);
                g.Box(12, y, 5, 2, hot);
            }
            Clamp(44, 3);

            // A helical brass cutting edge over dark fluted steel.
            for (int y = 76; y < 110; y++)
            {
                int radius = 1 + (109 - y) * 13 / 31;
                for (int x = 15 - radius; x < 15 + radius; x++)
                {
                    int edge = Mathf.Min(x, 29 - x) - (15 - radius);
                    int phase = (y + x / 2) % 9;
                    if (radius > 3 && edge == 0 && phase >= 6) continue;
                    bool lit = x < 15;
                    int c = edge == 0 || phase == 5 ? ink :
                        phase == 0 ? (lit ? glint : gold) :
                        phase < 4 ? (lit ? gold : copper) :
                        phase == 4 ? bronze : lit ? steel : shadow;
                    if (edge > 1 && x == 14 - radius / 2) c = phase < 4 ? glint : phase > 6 ? rim : c;
                    g.Dot(x, y, c);
                }
            }
            g.Box(14, 104, 2, 6, gold);
            g.Box(14, 107, 2, 3, hot);
            Clamp(70, 0);
            return oilBits[i] = g.Sprite(pressure ? "Pressure drill" : "Steady drill", 0);
        }

        internal static Sprite OilImpact(bool pressure, int frame)
        {
            frame = Mathf.Clamp(frame, 0, 5);
            int index = (pressure ? 6 : 0) + frame;
            if (oilImpacts[index] != null) return oilImpacts[index];
            var g = new Grid(144, 144);
            int edge = pressure ? 0x2487ae : 0xe26e25;
            int light = pressure ? 0x3de5e3 : 0xffc034;
            int hot = pressure ? 0xdcfff1 : 0xffffcd;
            int radius = 11 + 16 * frame - frame * frame;
            int width = 6 - frame;

            // A bright contact, then an expanding ring that breaks into arcs.
            for (int y = -radius; y < radius; y++)
            for (int x = -radius; x < radius; x++)
            {
                float d = Mathf.Sqrt((x + .5f) * (x + .5f) + (y + .5f) * (y + .5f));
                if (d <= radius && d > radius - width)
                {
                    int sector = Mathf.FloorToInt(32 + 10 * Mathf.Atan2(y, x));
                    if (frame > 1 && (sector * 7 % 13) < 3 * (frame - 1)) continue;
                    g.Dot(72 + x, 72 + y, width > 2 && d > radius - 1 ? edge : d > radius - 3 ? light : hot);
                }
            }

            // Keep each ray and chip on its own trajectory across all six frames.
            for (int j = 0; j < 16; j++)
            {
                float angle = j * Mathf.PI / 8 + .08f * Mathf.Sin(j * 5);
                float dx = Mathf.Cos(angle), dy = Mathf.Sin(angle);
                int length = Mathf.Min(67, radius + (j % 4 == 0 ? 32 : j % 2 == 0 ? 18 : 5));
                int start = frame < 2 ? 0 : radius - 16 + frame * 3;
                for (int r = length - 1; r >= start && frame < 5; r--)
                {
                    int x = 72 + Mathf.RoundToInt(dx * r), y = 72 + Mathf.RoundToInt(dy * r);
                    int size = (length - r) * (4 - frame) / 42;
                    g.Box(x - size, y - size, 2 * size + 1, 2 * size + 1, light);
                    if (size > 1) g.Box(x - 1, y - 1, 3, 3, hot);
                    else g.Dot(x, y, hot);
                }
                if (frame == 0) continue;
                float travel = radius * (.69f + (j * 5 % 7) * .047f);
                int u = Mathf.RoundToInt(72 + dx * travel - dy * 5);
                int v = Mathf.RoundToInt(72 + dy * travel + dx * 5 + frame * (frame - 4));
                if (j % 3 == 0)
                {
                    g.Box(u - 1, v - 3, 4, 7, 0x171327);
                    g.Box(u - 3, v - 2, 7, 5, 0x171327);
                    g.Box(u - 2, v - 1, 5, 3, 0x674361);
                    g.Box(u - 1, v - 2, 3, 5, 0x9d6a67);
                    g.Box(u - 1, v - 2, 2, 1, light);
                    g.Dot(u - 2, v - 1, hot);
                }
                else
                {
                    g.Box(u - 1, v, 3, 1, light);
                    g.Box(u, v - 1, 1, 3, hot);
                }
            }
            if (frame < 2)
            {
                int core = 10 + 4 * frame;
                for (int y = -core; y <= core; y++)
                {
                    int span = Mathf.RoundToInt(Mathf.Sqrt(core * core - y * y));
                    g.Box(72 - span, 72 + y, 2 * span + 1, 1, hot);
                }
            }
            if (frame >= 3)
                for (int p = 0; p < g.pixels.Length; p++)
                    if (g.pixels[p].a != 0) g.pixels[p].a = (byte)((6 - frame) * 70);
            return oilImpacts[index] = g.Sprite((pressure ? "Pressure impact " : "Steady impact ") + frame, 0);
        }
    }
}
