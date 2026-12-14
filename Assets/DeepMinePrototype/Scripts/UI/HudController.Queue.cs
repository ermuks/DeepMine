using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The pick's queue as a chip beside my miner's capsule: the pick, how many strikes are waiting, and a cross
    /// (storyboard S7 4). The cross is the only thing that cancels them; Esc no longer does. Shown only while something
    /// waits. With the pointer on the chip its rings in the world are drawn brighter: chip and rings are one thing
    /// (critique L3).
    /// </summary>
    public sealed partial class HudController
    {
        private const float QueueChipWidth = 104f;
        private RectTransform queueChip;
        private CanvasGroup queueGroup;
        private Text queueCount;
        private UiKit.UiButton queueCancel;
        private UiHoverFlag queueHover;
        private int queueShown = -1;
        private bool queueUp;
        private float queueAtWidth = -1f;

        private void BuildQueueChip()
        {
            queueChip = UiKit.Rect("QueueChip", chrome);
            UiKit.OwnCanvas(queueChip, true);
            queueGroup = queueChip.gameObject.AddComponent<CanvasGroup>();
            queueGroup.alpha = 0f;
            queueGroup.blocksRaycasts = false;
            Image bg = UiKit.Chip("Bg", queueChip);
            UiKit.Stretch(bg.rectTransform, 0, 0, 0, 0);
            queueHover = bg.gameObject.AddComponent<UiHoverFlag>();
            Image pick = UiKit.Icon(queueChip, UiKit.Ic("pickaxe", 20f), 20f, Theme.Bone);
            pick.raycastTarget = false;
            UiKit.TopLeft(pick.rectTransform, Theme.S12, 10f, 20f, 20f);
            queueCount = UiKit.Lift(UiKit.Bold(queueChip, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
            queueCount.raycastTarget = false;
            UiKit.TopLeft(queueCount.rectTransform, Theme.S12 + 20f + Theme.S8, 10f, 28f, 20f);
            queueCancel = UiKit.IconButton(queueChip, UiKit.Ic("close", 16f), 32f, 16f, ButtonKind.Ghost, CancelQueue);
            UiKit.Place(queueCancel.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-4f, 0f), new Vector2(32f, 32f));
            queueCancel.Tip(loc.T("tip.cancel"), null);
            queueChip.gameObject.SetActive(false);
        }

        private void CancelQueue()
        {
            w.Player.CancelAll(w);
            InputProbe.Log("cancel_orders chip");
            slowTimer = 0f;
        }

        /// <summary>Ten times a second: the count is written only when it changed, the chip moved only when the capsule's width did.</summary>
        private void UpdateQueueChip()
        {
            PlayerAgent p = w.Player;
            int waiting = p.Queue.Count;
            int count = waiting > 0 ? waiting + (p.Current != null ? 1 : 0) : 0;
            bool on = count > 0;
            if (on && count != queueShown)
            {
                queueShown = count;
                queueCount.text = UiFmt.Count(count);
            }
            if (on && capsuleWidth != queueAtWidth)
            {
                queueAtWidth = capsuleWidth;
                UiKit.Place(queueChip, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(Theme.Edge + capsuleWidth + Theme.S8, Theme.Edge + (CapsuleHeight - ChipHeight) * 0.5f), new Vector2(QueueChipWidth, ChipHeight));
            }
            if (on != queueUp)
            {
                queueUp = on;
                queueGroup.blocksRaycasts = on;
                if (on)
                {
                    queueChip.gameObject.SetActive(true);
                }
                UiMotion.Alpha(queueGroup, on ? 1f : 0f, 0.12f, on ? Ease.OutCubic : Ease.InCubic);
            }
            QueueChipHot = on && (queueHover.Over || queueCancel.Fx.Hover);
        }
    }

    /// <summary>Whether the pointer is on this graphic; read by its owner, no callback and no allocation.</summary>
    public sealed class UiHoverFlag : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public bool Over;

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            Over = true;
        }

        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
        {
            Over = false;
        }

        private void OnDisable()
        {
            Over = false;
        }
    }
}
