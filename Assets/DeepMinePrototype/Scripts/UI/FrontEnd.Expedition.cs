using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private float signalPoll;
        private Text lanternRange;
        private int lanternRangeShown;
        private Language lanternLanguage;

        private string NextPost() => ColonyText("다음 ", "Next ", "次は ") + UiFmt.Length(w.StageDepthOf(w.StageNumber + 1));

        private void BuildSaleTip(RectTransform panel)
        {
            MineArt.ShiftPlate(panel).raycastTarget = false;
            var tip = UiKit.Line(panel, ColonyText("책상 모니터에서 광물 판매  ·  오른쪽 문으로 출근",
                "Desk monitor to sell ore  ·  Right door to mine",
                "机の端末で鉱石売却  ·  右のドアから出勤"), Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.Stretch(tip.rectTransform, 16, 0, 16, 0);
            tip.raycastTarget = false;
        }

        // Show the player's actual clue radius in the existing layer slot.
        private void ShowLanternRange(bool active)
        {
            bool wasActive = lanternRange != null && lanternRange.gameObject.activeSelf;
            if (!active && !wasActive) return;
            if (lanternRange == null)
            {
                lanternRange = FieldText(stripRoot, "", 66, 33, 128, 26, Theme.F15, Theme.Info);
                lanternRange.name = "Lantern range";
                lanternRangeShown = -1;
            }
            if (active != wasActive)
            {
                lanternRange.gameObject.SetActive(active);
                if (fieldGoal != null) fieldGoal.gameObject.SetActive(!active);
            }
            if (!active) return;
            int cm = w.FindRange;
            if (cm == lanternRangeShown && lanternLanguage == loc.Current) return;
            lanternRangeShown = cm;
            lanternLanguage = loc.Current;
            lanternRange.text = ColonyText("탐사등  ", "Lantern  ", "探知灯  ") +
                (cm * WorldConstants.CellSize).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + UiFmt.Nb + "m";
        }

        private void TickLanternRange(float dt)
        {
            bool check = stripOn && !stageBusy && !w.DispatchOnly && w.SurveyRadius > 0 && !ColonyMapOpen && !RelicBookOpen;
            signalPoll -= dt;
            if (check && signalPoll > 0) return;
            signalPoll = check ? .16f : 0f;
            ShowLanternRange(check && !w.Player.StageHidden && !w.Player.StageOut && w.LanternScanPercent > 0);
        }
    }
}
