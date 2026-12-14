using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// The pointer says which tool is in hand. Four hardware cursors drawn once in code: pixel art on a 16x16 grid shown
    /// at 32x32, a two-pixel dark outline so they read on bright sky and on dark rock alike. Chosen every frame from the
    /// mode, the drag state and whether the pointer is over the interface; set only when the choice changes.
    /// </summary>
    public static class UiCursor
    {
        public sealed class Shape
        {
            public string Name;
            public Texture2D Texture;
            /// <summary>The point that clicks, in pixels from the top-left corner of the texture.</summary>
            public Vector2 Hotspot;
        }

        private const int Grid = 16;
        private const int Pixel = 2;

        /// <summary>The normal view and everything over the interface.</summary>
        public static Shape Arrow;
        /// <summary>The normal view while a left drag moves the view.</summary>
        public static Shape Grab;
        /// <summary>Lift and outpost placement.</summary>
        public static Shape Place;
        public static Shape Demolish;

        /// <summary>The cursor set last (null before the first Tick). The recorder draws this where the pointer is.</summary>
        public static Shape Current;

        private static readonly string[] ArrowRows =
        {
            "X...............",
            "XX..............",
            "XoX.............",
            "XooX............",
            "XoooX...........",
            "XooooX..........",
            "XoooooX.........",
            "XooooooX........",
            "XoooooooX.......",
            "XooooXXXXX......",
            "XooXooX.........",
            "XoX.XooX........",
            "XX..XooX........",
            ".....XX.........",
            "................",
            "................",
        };

        private static readonly string[] GrabRows =
        {
            "................",
            "................",
            "................",
            "....XX.XX.XX....",
            "...XooXooXooXX..",
            "...XooXooXooXoX.",
            "..XXooooooooooX.",
            ".XoXooooooooooX.",
            ".XooooooooooooX.",
            ".XooooooooooooX.",
            "..XoooooooooooX.",
            "..XooooooooooX..",
            "...XoooooooooX..",
            "....XooooooooX..",
            "....XXXXXXXXXX..",
            "................",
        };

        private static readonly string[] PlaceRows =
        {
            "XXXXX.....XXXXX.",
            "XoooX.....XoooX.",
            "XoXXX.....XXXoX.",
            "XoX.........XoX.",
            "XXX....X....XXX.",
            "......XtX.......",
            ".....XXtXX......",
            "....XtttttX.....",
            ".....XXtXX......",
            "......XtX.......",
            "XXX....X....XXX.",
            "XoX.........XoX.",
            "XoXXX.....XXXoX.",
            "XoooX.....XoooX.",
            "XXXXX.....XXXXX.",
            "................",
        };

        private static readonly string[] DemolishRows =
        {
            ".XX.........XX..",
            "XrrX.......XrrX.",
            "XrrrX.....XrrrX.",
            ".XrrrX...XrrrX..",
            "..XrrrX.XrrrX...",
            "...XrrrXrrrX....",
            "....XrrrrrX.....",
            ".....XrrrX......",
            "....XrrrrrX.....",
            "...XrrrXrrrX....",
            "..XrrrX.XrrrX...",
            ".XrrrX...XrrrX..",
            "XrrrX.....XrrrX.",
            "XrrX.......XrrX.",
            ".XX.........XX..",
            "................",
        };

        /// <summary>Builds the four textures once; later calls (the HUD is rebuilt on a language switch) reuse them.</summary>
        public static void Init()
        {
            if (Arrow != null)
            { return; }
            Arrow = Make("arrow", ArrowRows, 0, 0);
            Grab = Make("grab", GrabRows, 8, 8);
            Place = Make("place", PlaceRows, 7, 7);
            Demolish = Make("demolish", DemolishRows, 7, 7);
        }

        /// <summary>Once a frame: dragging the view wins, then the interface (always the arrow), then the tool in hand.</summary>
        public static void Tick(InteractionMode mode, bool draggingView, bool overUi)
        {
            Shape want = Arrow;
            if (draggingView)
            {
                want = Grab;
            }
            else if (!overUi)
            {
                switch (mode)
                {
                    case InteractionMode.BuildOutpost:
                        want = Place;
                        break;
                    case InteractionMode.Demolish:
                        want = Demolish;
                        break;
                }
            }
            Set(want);
        }

        public static void Set(Shape shape)
        {
            if (shape == null || ReferenceEquals(shape, Current))
            { return; }
            Current = shape;
            Cursor.SetCursor(shape.Texture, shape.Hotspot, CursorMode.Auto);
        }

        private static Shape Make(string name, string[] rows, int hotX, int hotY)
        {
            int size = Grid * Pixel;
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.name = "Cursor_" + name;
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            Color32 outline = new Color32(14, 18, 24, 255);
            Color32 fill = Theme.Bone;
            Color32 build = Theme.ModeBuild;
            Color32 danger = Theme.Danger;
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < Grid; y++)
            {
                for (int x = 0; x < Grid; x++)
                {
                    char ch = rows[y][x];
                    Color32 c = ch == 'X' ? outline : (ch == 'o' ? fill : (ch == 't' ? build : (ch == 'r' ? danger : clear)));
                    for (int dy = 0; dy < Pixel; dy++)
                    {
                        // Texture rows run bottom-up; the art is written top-down.
                        int row = size - 1 - (y * Pixel + dy);
                        for (int dx = 0; dx < Pixel; dx++)
                        {
                            px[row * size + x * Pixel + dx] = c;
                        }
                    }
                }
            }
            t.SetPixels32(px);
            t.Apply(false, false);
            Shape s = new Shape();
            s.Name = name;
            s.Texture = t;
            // The middle of the art pixel that points.
            s.Hotspot = new Vector2(hotX * Pixel + 1, hotY * Pixel + 1);
            return s;
        }
    }
}
