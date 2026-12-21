using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    // Same numeric destinations as the existing tutorial and input probes.
    internal enum OfficeItem { Desk, Door, Board, Window, Ledger, Operations, Bathhouse, Market }

    // The hit rectangles never move with the little animated accents. A drag
    // bubbles up to OfficePan and cancels the click on the original prop.
    internal sealed class OfficeProp : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal RectTransform Bounds { get; private set; }
        internal bool Hovered { get; private set; }
        internal bool Locked { get; private set; }
        internal Text Detail { get; private set; }
        internal RectTransform Label { get; private set; }
        private Text caption;
        private string actionName;
        private int direction;
        private Image icon, plate, highlight, stem;
        private Sprite guidePlate;
        private Vector2 labelPoint;
        private RectTransform sign;
        private float signWidth;
        private Image signIcon, signPlate;
        private Sprite restingSign;
        private Text signTitle;

        internal static OfficeProp Create(RectTransform parent, RectTransform captions, string name,
            Rect area, string iconName, string action, Vector2 point, float width, UnityEngine.Events.UnityAction click)
        {
            var hit = UiKit.Flat(name, parent, Color.clear);
            hit.raycastTarget = true;
            UiKit.Place(hit.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, area.position, area.size);
            var button = hit.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(click);
            var prop = hit.gameObject.AddComponent<OfficeProp>();
            prop.Bounds = hit.rectTransform;
            prop.labelPoint = point;
            var label = prop.Label = UiKit.Rect(name + " hint", captions);
            UiKit.Place(label, Vector2.zero, Vector2.zero, new Vector2(.5f, .5f), point, new Vector2(width, 46));
            prop.plate = MineArt.ShiftPlate(label);
            prop.guidePlate = prop.plate.sprite;
            // A flat tag with a leader to the actual hit area, not a second raised button.
            prop.highlight = UiKit.Flat("Action tag", label, OfficeDetails.FocusInk);
            prop.highlight.raycastTarget = false;
            UiKit.Stretch(prop.highlight.rectTransform, 4, 4, 4, 4);
            float gap = Mathf.Max(point.y-area.yMax, area.yMin-point.y)-24;
            if (gap > 0)
            {
                prop.stem = UiKit.Flat("Tag leader",label,UiKit.ActionInk);
                prop.stem.raycastTarget = false;
                float sign = point.y > area.yMax ? -1 : 1;
                UiKit.Center(prop.stem.rectTransform,0,sign*(24+gap*.5f),8,gap+10);
                var core = UiKit.Flat("Leader ink",prop.stem.rectTransform,prop.highlight.color);
                core.raycastTarget = false;
                UiKit.Stretch(core.rectTransform,2,0,2,0);
            }
            prop.icon = UiKit.Icon(label, UiKit.Ic(iconName), 24, Color.white);
            prop.icon.raycastTarget = false;
            prop.actionName = action;
            prop.caption = UiKit.Line(label, action, Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            prop.caption.raycastTarget = false;
            prop.Arrange(width);
            label.gameObject.SetActive(false);
            return prop;
        }

        private void Arrange(float width)
        {
            // Reserve the icon and margins (56), plus an offscreen arrow and space.
            width = Mathf.Max(width,Mathf.Ceil(caption.preferredWidth)+90);
            Label.sizeDelta = new Vector2(width,48);
            UiKit.Center(icon.rectTransform, 28 - width * .5f, 1, 24, 24);
            UiKit.Stretch(caption.rectTransform, 46, 2, 10, 0);
        }

        // The sign lives on the furniture, wholly within its existing click area.
        // Alt and hover replace it with the larger, viewport-clamped action tag.
        internal void AddSign(float width)
        {
            signWidth = width;
            sign = UiKit.Rect(name + " sign", Bounds);
            UiKit.Place(sign, Vector2.zero, Vector2.zero, new Vector2(.5f, .5f),
                labelPoint - Bounds.anchoredPosition, new Vector2(width, 48));
            signPlate = MineArt.ShiftPlate(sign, true);
            signPlate.raycastTarget = false;
            // Use a raised face for an action and reserve recessed brass for the mine report.
            restingSign = signPlate.sprite = MineArt.ActionFace(false);
            signIcon = UiKit.Icon(sign, icon.sprite, 26, Color.white);
            signIcon.raycastTarget = false;
            UiKit.TopLeft(signIcon.rectTransform, 12, 11, 26, 26);
            signTitle = UiKit.Line(sign, actionName, Theme.F18, UiKit.ActionInk, TextAnchor.MiddleCenter);
            signTitle.raycastTarget = false;
            signTitle.resizeTextForBestFit = true;
            signTitle.resizeTextMinSize = 14;
            signTitle.resizeTextMaxSize = Theme.F18;
            UiKit.Stretch(signTitle.rectTransform, 39, 4, 10, 4);
        }

        internal void SetSignPriority(bool primary)
        {
            signPlate.sprite = Locked ? MineArt.ActionFace(false, false) :
                primary ? MineArt.ActionFace(null, kind: ButtonKind.Primary) : restingSign;
            signTitle.color = Locked ? UiKit.MutedInk : UiKit.ActionInk;
            signTitle.fontStyle = primary ? FontStyle.Bold : FontStyle.Normal;
        }

        private void FitSign(Rect view)
        {
            // A door at the right edge of a narrow view can be only partly visible.
            // Keep its name on the clickable wood, never over a neighbouring prop.
            float left = Mathf.Max(view.xMin, Bounds.anchoredPosition.x) + 6;
            float right = Mathf.Min(view.xMax, Bounds.anchoredPosition.x + Bounds.rect.width) - 6;
            float width = Mathf.Min(Mathf.Floor(right - left), signWidth);
            bool show = width >= 110;
            if (sign.gameObject.activeSelf != show) sign.gameObject.SetActive(show);
            if (!show) return;
            bool iconFits = width >= 148;
            if (signIcon.enabled != iconFits)
            {
                signIcon.enabled = iconFits;
                UiKit.Stretch(signTitle.rectTransform, iconFits ? 39 : 10, 4, 10, 4);
            }
            if (sign.sizeDelta.x != width) sign.sizeDelta = new Vector2(width, 48);
            float centre = Mathf.Clamp(labelPoint.x, left + width * .5f, right - width * .5f);
            Vector2 at = new Vector2(centre, labelPoint.y) - Bounds.anchoredPosition;
            if (sign.anchoredPosition != at) sign.anchoredPosition = at;
        }

        internal void SetHiring(bool locked, string action)
        {
            if (actionName == action && Locked == locked) return;
            Locked = locked;
            direction = 0;
            caption.text = actionName = action;
            icon.sprite = UiKit.Ic(locked ? "lock" : "supplies");
            if (sign != null)
            {
                signIcon.sprite = icon.sprite;
                signTitle.text = action;
                SetSignPriority(false);
            }
            Arrange(locked ? 278 : 198);
        }

        internal void AddTotal()
        {
            Detail = UiKit.Line(Label, "", Theme.F18, Theme.Amber, TextAnchor.MiddleCenter);
            Detail.raycastTarget = false;
            UiKit.Stretch(Detail.rectTransform, Label.sizeDelta.x-98, 2, 8, 0);
            UiKit.Stretch(caption.rectTransform, 42, 2, 98, 0);
        }

        internal void ShowLabel(bool visible, Rect view)
        {
            if (Label.gameObject.activeSelf != visible) Label.gameObject.SetActive(visible);
            if (sign != null)
            {
                if (!visible) FitSign(view);
                else if (sign.gameObject.activeSelf) sign.gameObject.SetActive(false);
            }
            if (!visible) return;
            // Alt shows passive location tags. Only the object under the pointer
            // takes the bright action face; a locked board remains a dark notice.
            bool hot = Hovered && !Locked;
            plate.sprite = Locked ? MineArt.ActionFace(false,false) : guidePlate;
            highlight.enabled = hot;
            caption.color = Locked ? UiKit.MutedInk : hot ? UiKit.ActionInk : Theme.Bone;
            if (Detail != null) Detail.color = hot ? UiKit.ActionInk : Theme.Amber;
            int side = labelPoint.x < view.xMin ? -1 : labelPoint.x > view.xMax ? 1 : 0;
            if (stem != null) stem.gameObject.SetActive(hot && side == 0);
            if (direction != side)
            {
                direction = side;
                caption.text = side < 0 ? "◀ " + actionName : side > 0 ? actionName + " ▶" : actionName;
            }
            float margin = Label.sizeDelta.x * .5f + 10;
            Label.anchoredPosition = new Vector2(Mathf.Clamp(labelPoint.x, view.xMin + margin, view.xMax - margin),
                Mathf.Clamp(labelPoint.y, view.yMin + 32, view.yMax - 32));
        }

        public void OnPointerEnter(PointerEventData e)
        {
            Hovered = true;
            if (!Locked) MineAudio.EnterHover(this, e);
        }

        public void OnPointerExit(PointerEventData e) => Clear();
        private void OnDisable() => Clear();
        private void Clear()
        {
            Hovered = false;
            if (Label != null) Label.gameObject.SetActive(false);
            if (sign != null && !sign.gameObject.activeSelf) sign.gameObject.SetActive(true);
            MineAudio.ExitHover(this);
        }
    }
}
