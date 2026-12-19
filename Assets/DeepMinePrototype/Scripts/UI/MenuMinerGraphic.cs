using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The title sits on a screen-space canvas. Project the normal miner's articulated parts
    /// onto one UI mesh so their pose, grip, depth and blink all match the mine.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MenuMinerGraphic : Graphic
    {
        private SpriteRenderer[] parts;
        private Texture atlas;
        private float rim;

        // Optional copy behind a selected worker. The silhouette material reads
        // just the atlas alpha, so even dark parts get the same contrasting edge.
        internal void BindRim(CharacterVisualRig rig, Material mask, float width)
        {
            material = mask;
            rim = width;
            Bind(rig);
        }

        public override Texture mainTexture => atlas != null ? atlas : Texture2D.whiteTexture;

        internal void Bind(CharacterVisualRig rig)
        {
            raycastTarget = false;
            parts = (SpriteRenderer[])rig.renderers.Clone();
            foreach (var part in parts) part.forceRenderingOff = true;
            atlas = rig.toolRenderer.sprite.texture;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (parts == null) return;
            if (rim > 0)
            {
                Ring(mesh, rim * 1.55f, new Color32(21, 21, 42, 255));
                Ring(mesh, rim, new Color32(116, 255, 225, 255));
                return;
            }
            // Almost sorted. The pick moves behind the shoulders on the wind-up.
            for (int i = 1; i < parts.Length; i++)
            {
                var part = parts[i];
                int j = i;
                while (j > 0 && parts[j - 1].sortingOrder > part.sortingOrder)
                {
                    parts[j] = parts[j - 1];
                    j--;
                }
                parts[j] = part;
            }
            Paint(mesh, Vector3.zero, default);
        }

        private void Ring(VertexHelper mesh, float width, Color32 tint)
        {
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                    if (x != 0 || y != 0) Paint(mesh, new Vector3(x, y) * width, tint);
        }

        private void Paint(VertexHelper mesh, Vector3 shift, Color32 solid)
        {
            Matrix4x4 toCanvas = Matrix4x4.Translate(shift) * transform.worldToLocalMatrix;
            foreach (var part in parts)
            {
                Sprite sprite = part.sprite;
                if (!part.enabled || sprite == null) continue;
                var pose = toCanvas * part.transform.localToWorldMatrix;
                Vector2 min = -sprite.pivot / sprite.pixelsPerUnit;
                Vector2 max = min + sprite.rect.size / sprite.pixelsPerUnit;
                Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
                if (part.flipX) (uv.x, uv.z) = (uv.z, uv.x);
                int i = mesh.currentVertCount;
                Color32 tint = solid.a > 0 ? solid : (Color32)part.color;
                mesh.AddVert(pose.MultiplyPoint3x4(min), tint, new Vector2(uv.x, uv.y));
                mesh.AddVert(pose.MultiplyPoint3x4(new Vector2(min.x, max.y)), tint, new Vector2(uv.x, uv.w));
                mesh.AddVert(pose.MultiplyPoint3x4(max), tint, new Vector2(uv.z, uv.w));
                mesh.AddVert(pose.MultiplyPoint3x4(new Vector2(max.x, min.y)), tint, new Vector2(uv.z, uv.y));
                mesh.AddTriangle(i, i+1, i+2);
                mesh.AddTriangle(i, i+2, i+3);
            }
        }
    }
}
