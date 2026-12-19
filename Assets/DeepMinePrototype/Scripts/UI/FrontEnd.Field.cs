using UnityEngine;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private UiKit.UiButton cutSwitch;
        private int shownCharges;
        private int announcedTrips;
        private float nextHaulNews;

        public RectTransform CrosscutToggle => cutSwitch?.Rt;

        // The charge belongs to the player's next strike. Hide the control
        // until a worker has carried ore through an opening the player made.
        private void BuildCrosscut()
        {
            cutSwitch = UiKit.Button(crewOrders, UiKit.Ic("pickaxe"), "", Theme.F18, ButtonKind.Secondary, () =>
            {
                w.ArmCrosscut(!w.CrosscutArmed);
                crewPoll = 0;
            });
            cutSwitch.Rt.name = "Team cut";
            UiKit.Place(cutSwitch.Rt, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 0),
                new Vector2(0, Theme.S8), new Vector2(160, HudController.ActionHeight));
            cutSwitch.Tip(ColonyText("협동 굴착", "Team cut", "共同掘削"), null,
                ColonyText("내가 연 길로 인부가 처음 짐을 나르면 1회 충전됩니다. 다음 한 번은 아래로 깊게, 옆으로 넓게 팝니다. 눌러서 아낄 수 있습니다.",
                    "Earn a cut when a worker first carries ore through a passage you opened. Aim down for depth or sideways for width. Click to save it.",
                    "自分で開いた道での初運搬で1回分を獲得。次の一振りで下なら深く、横なら広く掘れます。クリックで温存。"));
            cutSwitch.Rt.gameObject.SetActive(false);
        }

        private void RefreshCrosscut()
        {
            int gained = w.HaulChargeCount - shownCharges;
            shownCharges = w.HaulChargeCount;
            bool visible = w.Crosscuts > 0;
            if (visible != cutSwitch.Rt.gameObject.activeSelf) cutSwitch.Rt.gameObject.SetActive(visible);
            if (!visible)
            {
                ShowHaulSaving();
                return;
            }
            cutSwitch.SetText((w.CrosscutArmed ? ColonyText("협동 ", "Cut ", "共同 ") :
                ColonyText("보관 ", "Hold ", "温存 ")) + w.Crosscuts + "/3");
            cutSwitch.SetSelected(w.CrosscutArmed,true);
            if (gained > 0 && crewNotice <= 0 && w.CrewOrderNow != CrewOrder.Rally)
            {
                crewNews = ColonyText("내가 연 길 첫 운반 · 협동 +", "First haul · Cut +", "開いた道の初運搬 · 共同 +") + gained;
                crewCaption.text = crewNews;
                crewNotice = 2;
            }
            else ShowHaulSaving();
        }

        private void ShowHaulSaving()
        {
            // Use the order panel's existing caption. Preserve the first
            // charge, rally instructions and other active notices. At 10x,
            // several hauls can share a single acknowledgement.
            if (!w.ContinuousMining || ReportingRelay || w.ExpressTrips <= 0 || announcedTrips == w.ExpressTrips ||
                w.ExpressSecondsSaved < .1 || w.CrewOrderNow == CrewOrder.Rally ||
                crewNotice > 0f || w.CrewRushSeconds > 0 || Time.unscaledTime < nextHaulNews) return;
            announcedTrips = w.ExpressTrips;
            if (w.Clock.SimTime - w.ExpressAt > 45) return;
            string saved = HaulSaving();
            crewNews = ColonyText("지름길 · 운반 시간 총 " + saved + " 절약",
                "Shortcut · Haul time saved " + saved, "近道 · 運搬時間を計" + saved + "短縮");
            crewCaption.text = crewNews;
            crewNotice = 3;
            nextHaulNews = Time.unscaledTime + 18;
        }
    }
}
