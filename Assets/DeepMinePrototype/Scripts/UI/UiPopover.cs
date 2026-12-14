using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// A small panel that hangs on the control that opened it: the locked states of the rail and my miner's details.
    /// It grows out of the corner next to its anchor (fade + scale 0.96 to 1, 110 ms) and fades away in 80 ms; IsOpen
    /// and its raycasts follow the logical state at once. Modal: a clear full-screen blocker closes it on an outside
    /// click and keeps that click from the world. Not modal: it stays up beside the game until its owner closes it.
    /// </summary>
    public sealed class UiPopover
    {
        /// <summary>Content parent. The owner sets its size before Show.</summary>
        public RectTransform Panel;
        private readonly RectTransform layer;
        private readonly Image blocker;
        private readonly CanvasGroup group;
        private readonly Action hide;
        private bool open;

        public bool IsOpen
        {
            get { return open; }
        }

        public UiPopover(RectTransform popLayer, bool modal)
        {
            layer = popLayer;
            hide = Hide;
            Transform parent = layer;
            if (modal)
            {
                blocker = UiKit.Flat("PopBlocker", layer, Theme.Clear);
                UiKit.Stretch(blocker.rectTransform, 0, 0, 0, 0);
                Button b = blocker.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                Navigation nav = b.navigation;
                nav.mode = Navigation.Mode.None;
                b.navigation = nav;
                b.onClick.AddListener(Close);
                blocker.gameObject.SetActive(false);
                parent = blocker.transform;
            }
            Panel = UiKit.Rect("Popover", parent);
            Panel.anchorMin = Vector2.zero;
            Panel.anchorMax = Vector2.zero;
            group = Panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            UiKit.Shadow(Panel);
            // Solid: it may lie over a sheet, and text under a translucent surface would show through.
            Image bg = UiKit.Panel("Bg", Panel, Theme.Ink800Solid);
            UiKit.Stretch(bg.rectTransform, 0, 0, 0, 0);
            UiKit.Outline(Panel, 12);
            if (!modal)
            {
                Panel.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Opens against the anchor. Left: to its left, top edges level. Above: over it, right edges level. Kept inside
        /// the screen either way.
        /// </summary>
        public void Show(RectTransform anchor, TipSide side, float gap)
        {
            Vector2 min;
            Vector2 max;
            UiKit.CornersIn(anchor, layer, out min, out max);
            Rect area = layer.rect;
            Vector2 size = Panel.sizeDelta;
            float right;
            float top;
            if (side == TipSide.Left)
            {
                right = min.x - area.xMin - gap;
                top = max.y - area.yMin;
                Panel.pivot = new Vector2(1f, 1f);
            }
            else
            {
                right = max.x - area.xMin;
                top = max.y - area.yMin + gap + size.y;
                Panel.pivot = new Vector2(1f, 0f);
            }
            right = Mathf.Clamp(right, size.x + Theme.S8, Mathf.Max(size.x + Theme.S8, area.width - Theme.S8));
            top = Mathf.Clamp(top, size.y + Theme.S8, Mathf.Max(size.y + Theme.S8, area.height - Theme.S8));
            Panel.anchoredPosition = new Vector2(right, side == TipSide.Left ? top : top - size.y);
            GameObject shown = blocker != null ? blocker.gameObject : Panel.gameObject;
            bool wasHidden = !shown.activeSelf;
            shown.SetActive(true);
            if (blocker != null)
            {
                blocker.raycastTarget = true;
            }
            group.blocksRaycasts = true;
            group.interactable = true;
            open = true;
            if (wasHidden)
            {
                group.alpha = 0f;
                Panel.localScale = new Vector3(0.96f, 0.96f, 1f);
            }
            UiMotion.Alpha(group, 1f, Theme.MenuIn, Ease.OutCubic);
            UiMotion.Scale(Panel, 1f, Theme.MenuIn, Ease.OutCubic);
        }

        public void Close()
        {
            if (!open)
            { return; }
            open = false;
            // The next click already belongs to whatever is under it.
            if (blocker != null)
            {
                blocker.raycastTarget = false;
            }
            group.blocksRaycasts = false;
            group.interactable = false;
            // The control under the pointer waits its full delay before its tooltip (it flashed as the pointer left).
            UiTooltip.Cool();
            if (!Panel.gameObject.activeInHierarchy)
            {
                UiMotion.Alpha(group, 0f, 0f);
                Hide();
                return;
            }
            // Fast at first, on the one group: a slow start stood at full strength and then popped (critique round 2, M6).
            UiMotion.Alpha(group, 0f, Theme.MenuOut, Ease.OutCubic, 0f, hide);
            UiMotion.Scale(Panel, 0.97f, Theme.MenuOut, Ease.OutCubic);
        }

        private void Hide()
        {
            if (open || Panel == null)
            { return; }
            if (blocker != null)
            {
                blocker.gameObject.SetActive(false);
            }
            else
            {
                Panel.gameObject.SetActive(false);
            }
        }
    }
}
