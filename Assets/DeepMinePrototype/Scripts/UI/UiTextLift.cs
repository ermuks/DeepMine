using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The interface font sets digits, Latin letters and Hangul low in their line: a label centred by its box reads
    /// 2 to 3 px under the middle of a chip or a button, next to an icon that sits exactly on it. This lifts the glyphs
    /// by whole pixels when the text mesh is built (on a text change, never per frame), so text and icon share one
    /// centre line. Add it with UiKit.Lift.
    /// </summary>
    public sealed class UiTextLift : BaseMeshEffect
    {
        public float Pixels;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || Pixels == 0f)
            { return; }
            UIVertex v = default(UIVertex);
            int count = vh.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.position.y += Pixels;
                vh.SetUIVertex(v, i);
            }
        }
    }
}
