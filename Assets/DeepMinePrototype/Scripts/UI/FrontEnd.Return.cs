using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private bool returnShown;
        private RectTransform returnRow;
        private void TickReturnStatus(bool closing)
        {
            if (closing && returnRow == null)
            {
                returnRow = UiKit.Rect("Finishing shift",stripRoot);
                UiKit.Place(returnRow,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(.5f,1),
                    new Vector2(0,-6),new Vector2(230,44));
                MineArt.ShiftPlate(returnRow).raycastTarget = true;
                var note = UiKit.Line(returnRow,ColonyText("작업 마무리 중","Finishing work","作業終了中"),
                    Theme.F15,Theme.Bone,TextAnchor.MiddleCenter);
                UiKit.Stretch(note.rectTransform,4,4,4,4);
            }
            if (returnRow != null && returnRow.gameObject.activeSelf != closing) returnRow.gameObject.SetActive(closing);
        }
    }
}
