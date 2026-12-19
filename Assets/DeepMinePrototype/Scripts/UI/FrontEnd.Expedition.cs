using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private Text relicSignal;
        private RectTransform signalFrame;
        private int signalShown = -1;
        private float signalPoll;

        private string NextPost() => ColonyText("다음 ", "Next ", "次は ") + UiFmt.Length(w.StageDepthOf(w.StageNumber + 1));

        private void BuildSaleTip(RectTransform panel)
        {
            MineArt.ShiftPlate(panel).raycastTarget = false;
            var tip = UiKit.Line(panel, ColonyText("배낭이 차면 자동 판매  ·  책상에서 강화  ·  오른쪽 문으로 출근",
                "Full bags auto-sell  ·  Desk for upgrades  ·  Right door to mine",
                "満杯で自動売却  ·  机で強化  ·  右のドアから出勤"), Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.Stretch(tip.rectTransform, 16, 0, 16, 0);
            tip.raycastTarget = false;
        }

        private void TickRelicSignal(float dt)
        {
            bool check = stripOn && !stageBusy && !w.DispatchOnly && w.SurveyRadius > 0 && !ColonyMapOpen && !RelicBookOpen;
            signalPoll -= dt;
            if (check && signalPoll > 0) return;
            signalPoll = .16f;
            if (!check || !w.RelicBearing(out int dx, out int dy, out int band, out int farRange))
            {
                if (signalFrame != null && signalFrame.gameObject.activeSelf) signalFrame.gameObject.SetActive(false);
                return;
            }
            if (signalFrame == null)
            {
                signalFrame = UiKit.Rect("Relic bearing", stripRoot);
                MineArt.ShiftPlate(signalFrame);
                signalFrame.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                relicSignal = UiKit.Line(signalFrame, "", Theme.F15, Theme.Amber, TextAnchor.MiddleCenter);
                UiKit.Stretch(relicSignal.rectTransform, 6, 6, 2, 2);
                relicSignal.raycastTarget = false;
                signalShown = -1;
            }
            if (!signalFrame.gameObject.activeSelf) signalFrame.gameObject.SetActive(true);
            bool rushing = rushTag != null && rushTag.gameObject.activeSelf;
            int code = ((dx + 1) * 3 + dy + 1 + (band + farRange) * 9) * 2 + (rushing ? 1 : 0);
            if (code == signalShown) return;
            signalShown = code;
            UiKit.TopLeft(signalFrame, (StripWidth - 334) * .5f, StripHeight + (rushing ? 66 : 8), 334, 38);
            string where = dx == 0 && dy == 0 ? ColonyText("바로 근처", "Nearby", "すぐ近く") :
                (dy > 0 ? ColonyText("위 ", "Up ", "上 ") : dy < 0 ? ColonyText("아래 ", "Down ", "下 ") : "") +
                (dx > 0 ? ColonyText("오른쪽", "Right", "右") : dx < 0 ? ColonyText("왼쪽", "Left", "左") : "");
            string range = band == 1 ? ColonyText("근처를 채굴", "Dig nearby", "近くを掘る") :
                band == 2 ? "8–15 m" : band == 3 ? "15–25 m" :
                farRange > 0 ? farRange + "–" + (farRange + 5) + " m" : "25 m+";
            relicSignal.color = band == 1 ? Theme.Positive : Theme.Amber;
            relicSignal.text = ColonyText("유물   ", "Relic   ", "遺物   ") + where.Trim() + "   ·   " + range;
        }
    }
}
