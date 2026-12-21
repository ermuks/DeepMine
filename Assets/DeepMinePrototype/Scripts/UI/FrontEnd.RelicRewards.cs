using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private RelicLight pickupLight;
        private Image pickupGlint;
        private CanvasGroup pickupGroup;
        private float fullNoticeWidth, fullNoticeHeight;
        private bool pickupCompact;
        private const float PickupDuration = 3.5f;
        public bool RelicNoticeVisible => relicNotice != null && relicNotice.gameObject.activeInHierarchy;

        private void BuildPickupLight()
        {
            pickupGroup = relicNotice.gameObject.AddComponent<CanvasGroup>();
            pickupGroup.blocksRaycasts = pickupGroup.interactable = false;
            var glow = UiKit.Rect("Pickup light", relicNotice);
            UiKit.Place(glow,Vector2.up,Vector2.up,new Vector2(.5f,.5f),
                new Vector2(41,-41),new Vector2(640,540));
            glow.localScale = Vector3.one * .22f;
            pickupLight = glow.gameObject.AddComponent<RelicLight>();
            pickupLight.raycastTarget = false;
        }

        private void AnimatePickup()
        {
            float age = PickupDuration - noticeTime;
            bool still = DeviceSettings.ReduceMotion;
            float rise = Mathf.SmoothStep(0f,1f,age/.22f);
            float flash = still ? 0 : rise * (1f - Mathf.SmoothStep(0f,1f,(age-.22f)/.42f));
            pickupLight.Animate(age, still);
            relicNoticeIcon.rectTransform.localScale = Vector3.one * (1f + .29f * flash);
            pickupGlint.color = new Color(1,1,1,flash);
            pickupGroup.alpha = Mathf.Clamp01(noticeTime/.22f);
            if (relicNotice.GetSiblingIndex() != layer.childCount - 1)
                relicNotice.SetAsLastSibling();
        }

        // A narrow notification, independent of game speed. The monitor and
        // other sheets remain interactive even if a worker just crossed a mark.
        private void PlaceRelicNotice(bool signVisible,bool placing)
        {
            bool compact = StagePageOpen || ConfirmOpen || SystemOpen || ColonyMapOpen || w.OilFieldReached;
            bool center = compact || StageHubOpen || !stripOn;
            float top = BookHeight+MapHeight+2*QuickGap+(signVisible ? MapHeight+QuickGap : 0)+(placing ? 74 : 0);
            if (workTools != null && workTools.gameObject.activeSelf)
                top = -workTools.anchoredPosition.y + workTools.sizeDelta.y + QuickGap - Theme.Edge;
            if (compact) top = 0;
            else if (center) top = StripHeight + QuickGap;
            float width = compact ? Mathf.Max(414, fullNoticeWidth + 114) : fullNoticeWidth;
            if (compact != pickupCompact)
            {
                pickupCompact = compact;
                var origin = compact ? new Vector2(27,-21) : new Vector2(41,-41);
                pickupLight.rectTransform.anchoredPosition = origin;
                pickupLight.rectTransform.localScale = Vector3.one * (compact ? .12f : .22f);
                relicNoticeIcon.rectTransform.anchoredPosition = origin;
                relicNoticeIcon.rectTransform.sizeDelta = Vector2.one * (compact ? 30 : 48);
                UiKit.TopLeft(pickupGlint.rectTransform,compact ? 28 : 46,compact ? 0 : 4,32,32);
                if (compact)
                {
                    UiKit.TopLeft(relicNoticeTitle.rectTransform,56,8,152,26);
                    UiKit.TopStrip(relicNoticeName.rectTransform,212,14,4,34);
                }
                else
                {
                    UiKit.TopLeft(relicNoticeTitle.rectTransform,78,9,230,26);
                    UiKit.TopStrip(relicNoticeName.rectTransform,78,14,34,34);
                }
            }
            float right = center ? (hud.LogicalSize.x - width) * .5f : Theme.Edge;
            relicNotice.anchoredPosition = new Vector2(-right, compact ? -3 : -Theme.Edge-top);
            relicNotice.sizeDelta = new Vector2(width,compact ? 42 : fullNoticeHeight);
            relicNoticeEffect.gameObject.SetActive(!compact);
            relicNoticeChange.gameObject.SetActive(!compact && relicNoticeChange.text.Length > 0);
        }

        private string RelicDelta(RelicState item)
        {
            int id = item.Id;
            var locale = CultureInfo.InvariantCulture;
            if (decimal.TryParse(item.ValueBefore, NumberStyles.Number, locale, out var a)
                && decimal.TryParse(item.ValueAfter, NumberStyles.Number, locale, out var b) && a != b)
            {
                string unit = id switch
                {
                    RelicCatalog.Strap or RelicCatalog.Satchel => " kg",
                    RelicCatalog.Wheel or RelicCatalog.Hook => " m/s",
                    RelicCatalog.Hammer => loc.T("unit.per_sec"),
                    RelicCatalog.Glass or RelicCatalog.Bell => " " + loc.T("unit.sec"),
                    RelicCatalog.Compass or RelicCatalog.Star => " cm",
                    RelicCatalog.Ember => " m",
                    RelicCatalog.Seal => DigText("회", "", "回"),
                    _ => ""
                };
                // Show the change in sale price relative to the old rate, not the
                // contract's internal permille or a hypothetical wallet payment.
                if ((id == RelicCatalog.Scales || id == RelicCatalog.Heart) && a > 0)
                    return "100%  →  " + (b / a * 100).ToString("0.##", locale) + "%";
                return a.ToString("0.##",locale) + unit + "  →  " + b.ToString("0.##",locale) + unit;
            }
            return null;
        }

    }
}
