using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    // A stable body-sized target. Bubbles, antennae and name tags stay out of
    // the hit test, including where they overlap the window above the sofa.
    internal sealed class StaffHit : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private RectTransform bounds, nameplate;
        private Text label;
        internal bool Hovered { get; private set; }

        internal static StaffHit Create(RectTransform parent, int slot, System.Action inspect)
        {
            var hit = UiKit.Flat("Office worker " + (slot + 1), parent, Color.clear);
            hit.raycastTarget = true;
            var button = hit.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => inspect());
            var self = hit.gameObject.AddComponent<StaffHit>();
            self.bounds = hit.rectTransform;
            UiKit.Place(self.bounds, Vector2.zero, Vector2.zero, new Vector2(.5f, 0),
                Vector2.zero, Vector2.zero);
            return self;
        }

        // Most names in a large lobby are never hovered. Allocate the frame
        // only on first use, rather than a separate graphic tree per hire.
        private void BuildLabel()
        {
            nameplate = UiKit.Rect("Worker nameplate", bounds);
            UiKit.Place(nameplate, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 0),
                Vector2.zero, new Vector2(160, 44));
            MineArt.Frame(nameplate, Theme.Ink900Solid).raycastTarget = false;
            label = UiKit.Line(nameplate, "", Theme.F18, new Color32(137, 255, 226, 255), TextAnchor.MiddleCenter);
            label.supportRichText = false;
            UiKit.Stretch(label.rectTransform, 12, 0, 12, 0);
        }

        internal void Place(float x, float y, float dot, bool lit, WorkerAgent worker, bool ko)
        {
            // Keep the generous lateral target for moving workers but leave
            // the props above the feelers clickable.
            var size = new Vector2(20 * dot, MinerDots.Height * CharacterViewManager.WorkerScale * dot);
            if (bounds.sizeDelta != size) bounds.sizeDelta = size;
            bounds.anchoredPosition = new Vector2(x, y);
            if (lit && nameplate == null) BuildLabel();
            if (nameplate != null && nameplate.gameObject.activeSelf != lit) nameplate.gameObject.SetActive(lit);
            if (!lit) return;
            label.text = worker.Name(ko);
            float width = Mathf.Max(116, Mathf.Ceil(label.preferredWidth) + 38);
            nameplate.sizeDelta = new Vector2(width, 44);
            // The room is translated and scaled within the hub viewport.
            var room = (RectTransform)bounds.parent.parent;
            float left = -room.anchoredPosition.x / room.localScale.x;
            float right = left + ((RectTransform)room.parent).rect.width / room.localScale.x;
            float edge = width * .5f + 8;
            nameplate.anchoredPosition = new Vector2(Mathf.Clamp(x, left + edge, right - edge) - x, 3 * dot);
        }

        public void OnPointerEnter(PointerEventData e)
        {
            Hovered = true;
            MineAudio.EnterHover(this, e);
        }
        public void OnPointerExit(PointerEventData e) => OnDisable();
        private void OnDisable()
        {
            Hovered = false;
            if (nameplate != null) nameplate.gameObject.SetActive(false);
            MineAudio.ExitHover(this);
        }
    }

    // A soft, irregular screen printed texture. Vertex interpolation keeps the
    // pattern understated, without a per-frame texture or a blur camera.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class StaffShade : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            const int xCount = 92, yCount = 52;
            for (int j = 0; j <= yCount; ++j)
            {
                for (int i = 0; i <= xCount; ++i)
                {
                    float noise = Mathf.PerlinNoise(.28f * i, .24f * j) +
                        .43f * Mathf.PerlinNoise(1.73f * i, 1.38f * j);
                    var value = new Color32(11, 10, 23, (byte)(159 + 38 * noise));
                    int k = mesh.currentVertCount;
                    mesh.AddVert(new Vector3(rect.xMin + rect.width * i / xCount, rect.yMin + rect.height * j / yCount),
                        value, Vector2.zero);
                    if (i == 0 || j == 0) continue;
                    int bottom = k - xCount - 1;
                    mesh.AddTriangle(bottom - 1, k - 1, k);
                    mesh.AddTriangle(bottom - 1, k, bottom);
                }
            }
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class StaffPencil : MaskableGraphic
    {
        private static readonly string[] PixelRows =
        {
            "..........###..",
            ".........#rrr#.",
            "........#wprrr#",
            ".......#wwsppp#",
            "......#y#sssp#.",
            ".....#wyb#ss#..",
            "....#wyybo##...",
            "...#wyybo#.....",
            "..#wyybo#......",
            ".#wwybo#.......",
            ".#ttbo#........",
            ".#ttt#.........",
            "#iitt#.........",
            "#ii##..........",
            "###............"
        };
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            float d = r.height / PixelRows.Length;
            for (int row = 0; row < PixelRows.Length; row++)
            {
                for (int col = 0; col < PixelRows[row].Length; col++)
                {
                    char c = PixelRows[row][col];
                    if (c == '.') continue;
                    Color32 v = c switch
                    {
                        'w' => new Color32(255, 249, 200, 255), 'y' => new Color32(255, 196, 66, 255),
                        'b' => new Color32(242, 135, 35, 255), 'o' => new Color32(185, 82, 28, 255),
                        'r' => new Color32(251, 126, 110, 255), 'p' => new Color32(186, 62, 74, 255),
                        's' => new Color32(140, 171, 203, 255), 't' => new Color32(242, 199, 145, 255),
                        'i' => new Color32(84, 83, 109, 255), _ => new Color32(27, 20, 40, 255)
                    };
                    int k = mesh.currentVertCount;
                    float x = r.x + d * col, y = r.yMax - d * row;
                    mesh.AddVert(new Vector3(x, y), v, Vector2.zero);
                    mesh.AddVert(new Vector3(x + d, y), v, Vector2.zero);
                    mesh.AddVert(new Vector3(x + d, y - d), v, Vector2.zero);
                    mesh.AddVert(new Vector3(x, y - d), v, Vector2.zero);
                    mesh.AddTriangle(k, k+1, k+2);
                    mesh.AddTriangle(k, k+2, k+3);
                }
            }
        }
    }
}
