using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private const float CrewKeyWidth = 136f;
        private const float CrewKeyInset = 10f;
        private RectTransform crewOrders, crewBeacon, crewMilestone;
        private Text crewCaption, milestoneLabel, milestoneCount;
        private UiKit.Bar milestoneProgress;
        private readonly UiKit.UiButton[] crewKeys = new UiKit.UiButton[3];
        private int crewHeadcount, crewOldPromotions, crewOldHatches, crewOldRelays, crewOldRun;
        private float crewPoll, crewNotice, nextRelayNews;
        private string crewNews;

        private string CrewTraitLabel(Resume r)
        {
            switch (GameWorld.TraitOf(r))
            {
                case CrewTrait.Pick: return ColonyText("채굴 속도 +18%", "Dig +18%", "採掘速度 +18%");
                case CrewTrait.Climb: return ColonyText("등반 속도 +30%", "Climb +30%", "登坂速度 +30%");
                case CrewTrait.Pack: return ColonyText("적재량 +25%", "Load +25%", "積載量 +25%");
                case CrewTrait.Unload: return ColonyText("하역 시간 -60%", "Unload -60%", "荷下ろし -60%");
                default: return ColonyText("채굴 위력 +20%", "Mining power +20%", "採掘力 +20%");
            }
        }

        private void AddCrewKey(CrewOrder order, Sprite icon, string title, string detail, string caption = null)
        {
            var key = UiKit.Button(crewOrders, null, title, Theme.F18, ButtonKind.Secondary, () =>
            {
                if (w.SetCrewOrder(order))
                {
                    crewNews = caption ?? detail;
                    crewNotice = 3f;
                    crewPoll = 0;
                }
                else crewKeys[(int)order].Shake();
            });
            crewKeys[(int)order] = key;
            key.Rt.name = "CrewOrder" + order;
            // The workshop crystal has its own palette. Keep all three sprites in full colour.
            var glyph = UiKit.Icon(key.Rt, icon, Theme.IconInline, Color.white);
            UiKit.Size(glyph, Theme.IconInline, Theme.IconInline);
            glyph.transform.SetSiblingIndex(key.Label.transform.GetSiblingIndex());
            // Keep the full English label clear of its pickaxe at 720p.
            var row = key.Rt.GetComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(Theme.S8, Theme.S8, 0, 0);
            row.spacing = Theme.S8;
            MineArt.ShiftButton(key);
            key.SetSelectedColors(Theme.Amber, Theme.OnAmber);
            key.SetAccent(false, UiKit.ActionInk);
            key.Tip(title, null, detail);
            UiKit.TopLeft(key.Rt, CrewKeyInset + (int)order * (CrewKeyWidth + Theme.S8), 30f, CrewKeyWidth, HudController.ActionHeight);
        }

        private void BuildCrewOrders()
        {
            crewOrders = UiKit.Rect("CrewOrders", layer);
            MineArt.ShiftPlate(crewOrders);
            crewCaption = UiKit.Line(crewOrders, "", Theme.F15, Theme.Bone, TextAnchor.MiddleCenter);
            crewCaption.name = "Crew activity";
            crewCaption.supportRichText=false;
            FitStaffLine(crewCaption);
            UiKit.TopStrip(crewCaption.rectTransform, 10, 10, 5, 24);
            crewMilestone = UiKit.Rect("Crew unlock", crewOrders);
            var top = new Vector2(.5f, 1);
            UiKit.Place(crewMilestone, top, top, top, new Vector2(0, -5), new Vector2(204, 24));
            UiKit.TopLeft(UiKit.Icon(crewMilestone, UiKit.Ic("lock"), 18, Theme.Bone).rectTransform, 0, 3, 18, 18);
            milestoneLabel = FieldText(crewMilestone, "", 22, 0, 58, 24, Theme.F15, Theme.Bone, TextAnchor.MiddleCenter);
            milestoneProgress = UiKit.MakeBar(crewMilestone, Theme.Amber);
            MineArt.ShiftGauge(milestoneProgress);
            UiKit.TopLeft(UiKit.BarRect(milestoneProgress), 86, 7, 52, 10);
            UiKit.TopLeft(UiKit.Icon(crewMilestone, UiKit.Ic("helmet"), 20, Color.white).rectTransform, 146, 2, 20, 20);
            milestoneCount = FieldText(crewMilestone, "", 168, 0, 36, 24, Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
            AddCrewKey(CrewOrder.Down, UiKit.Ic("pickaxe"), ColonyText("하향", "Dig down", "深掘り"),
                ColonyText("가장 깊은 곳부터 팝니다", "Dig from the deepest point", "一番深い場所から掘ります"),
                ColonyText("더 깊은 지점 우선", "Depth first", "最深部を優先"));
            AddCrewKey(CrewOrder.Ore, MineArt.WorkshopGood(2), ColonyText("광맥", "Ore", "鉱脈"),
                ColonyText("무게당 가치 우선 · 옆으로 이어진 층을 더 캡니다", "High value per kg • follow exposed seams sideways", "重さ当たりの価値を優先・続く層は横も掘ります"),
                ColonyText("같은 층을 따라 연쇄 채굴", "Follow seams", "同じ層を連鎖採掘"));
            AddCrewKey(CrewOrder.Rally, UiKit.Ic("crew"), ColonyText("집결", "Rally", "集合"),
                ColonyText("내 위치에 집결 · 다음 곡괭이질로 지점 확정", "Rally here • next pick strike sets the target", "ここに集合 · 次の一振りで場所を決定"));

            BuildCrosscut();
            MineArt.ShiftButton(cutSwitch);
            crewBeacon = UiKit.Rect("Rally", layer);
            UiKit.Place(crewBeacon, Vector2.zero, Vector2.zero, new Vector2(.5f, 0), Vector2.zero, new Vector2(36, 52));
            var halo = UiKit.Icon(crewBeacon, UiKit.Ic("crew"), 28, Theme.Amber);
            UiKit.TopLeft(halo.rectTransform, 4, 0, 28, 28);
            var arrow = UiKit.Icon(crewBeacon, UiKit.Ic("chevron_down"), 20, Theme.Amber);
            UiKit.TopLeft(arrow.rectTransform, 8, 28, 20, 20);
            halo.raycastTarget = arrow.raycastTarget = false;
            crewBeacon.gameObject.SetActive(false);
        }

        private void TickCrewOrders(float dt)
        {
            // Let the first worker demonstrate one delivery before asking for orders.
            // Never hide a charged cut, an active order or a returning player's controls.
            bool ready = w.CrewSales > 0 || w.StageNumber > 1 || w.Crew.Count >= 2 ||
                w.DispatchOnly || w.Crosscuts > 0 || w.CrewOrderNow != CrewOrder.Down;
            bool visible = ready && stripOn && !stageBusy && !w.ReturningToPost &&
                !RelicBookOpen && !ColonyMapOpen && w.Crew.Count > 0;
            if (!visible)
            {
                if (crewOrders != null && crewOrders.gameObject.activeSelf) crewOrders.gameObject.SetActive(false);
                if (crewBeacon != null && crewBeacon.gameObject.activeSelf) crewBeacon.gameObject.SetActive(false);
                return;
            }
            if (crewOrders == null) BuildCrewOrders();
            if (!crewOrders.gameObject.activeSelf) crewOrders.gameObject.SetActive(true);
            bool rally = w.CrewOrderNow == CrewOrder.Rally;
            if (rally != crewBeacon.gameObject.activeSelf) crewBeacon.gameObject.SetActive(rally);
            if (rally)
                crewBeacon.anchoredPosition = hud.WorldToCanvas((w.CrewRallyX + .5) * WorldConstants.CellSize,
                    (w.CrewRallyY + .5) * WorldConstants.CellSize);
            crewNotice -= dt;
            crewPoll -= dt;
            if (crewPoll > 0 && crewOldRun == w.StageRuns) return;
            crewPoll = .2f;
            bool pair = w.Crew.Count >= 2 && !w.DispatchOnly;
            int count = pair ? 3 : 2;
            float width = 2 * CrewKeyInset + count * CrewKeyWidth + (count - 1) * Theme.S8;
            // Keep the queue's cancel button clear even when the player queues a new cut.
            float x = Mathf.Max(0f, hud.CrewCommandLeft + width * .5f - hud.LogicalSize.x * .5f);
            if (crewHeadcount != w.Crew.Count || crewOrders.anchoredPosition.x != x || crewKeys[2].Rt.gameObject.activeSelf != pair)
            {
                crewHeadcount = w.Crew.Count;
                if (crewHeadcount < 4)
                {
                    int required = crewHeadcount >= 2 ? 4 : 2;
                    milestoneLabel.text = required == 4 ? ColonyText("짐꾼", "Carrier", "運搬係") : ColonyText("집결", "Rally", "集合");
                    milestoneCount.text = crewHeadcount + "/" + required;
                    milestoneProgress.Set((float)crewHeadcount / required);
                }
                Vector2 anchor = new Vector2(.5f, 0);
                UiKit.Place(crewOrders, anchor, anchor, anchor, new Vector2(x, Theme.Edge),
                    new Vector2(width, 30f + HudController.ActionHeight + Theme.S8));
                crewKeys[2].Rt.gameObject.SetActive(pair);
            }
            // Switch the ink and brass face together so the caption never vanishes mid-fade.
            for (int i = 0; i < crewKeys.Length; ++i) crewKeys[i].SetSelected(i == (int)w.CrewOrderNow, true);
            if (crewOldRun != w.StageRuns)
            {
                bool firstObservation = crewOldRun == 0;
                // The first crossing can itself reveal the controls. RefreshCrosscut
                // compares with the last displayed count, including that first haul.
                crewOldRun = w.StageRuns;
                crewNotice = 0;
                if (w.CrewCoolingCells > 0)
                {
                    crewNews = ColonyText("추락 지점의 용암 냉각", "Cooled the accident site", "転落地点を冷却");
                    crewNotice = 4f;
                }
                else if (!firstObservation && w.CrewHatches > crewOldHatches)
                {
                    crewNews = ColonyText("인장 효과 · 새 인부 합류", "Twin Seal • new worker", "双子の印 · 作業員が合流");
                    crewNotice = 4f;
                }
                crewOldHatches = w.CrewHatches;
                crewOldRelays = w.CrewRelayCount;
                nextRelayNews = 0;
                crewOldPromotions = w.CrewPromotions;
            }
            if (crewNotice <= 0 && crewOldPromotions != w.CrewPromotions && w.LastCrewPromotion != null)
            {
                crewOldPromotions = w.CrewPromotions;
                WorkerAgent a = w.LastCrewPromotion;
                crewNews = (loc.IsKorean ? a.NameKo : a.NameEn) + ColonyText("  채굴 +", "  Dig +", "  採掘 +") + w.CrewMastery(a.Resume) * 8 + "%";
                crewNotice = 3;
            }
            bool milestone = false;
            if (crewNotice > 0)
                crewCaption.text = crewNews;
            else if (rally)
                crewCaption.text = ColonyText("집결 해제  ", "Resume after ", "解除まで ") + w.RallyCutsLeft +
                    ColonyText("회 채굴 또는 ", " digs or ", "回または ") + Mathf.CeilToInt(w.RallySeconds) +
                    ColonyText("초", "s", "秒");
            else if (w.DispatchOnly && host.CameraCtl.ObservedWorker is WorkerAgent watched)
                crewCaption.text = watched.Name(loc.IsKorean)+"  ·  "+PartyActivity((int)watched.State);
            else if (shownArrivals > 0)
                crewCaption.text = relayArrival;
            else if (w.CrewRushSeconds > 0)
                crewCaption.text = ColonyText("단체 작업 · 채굴 +25%", "Teamwork • dig +25%", "共同作業 · 採掘 +25%");
            else if (shownRelayProgress >= 0)
                crewCaption.text = relayCaption;
            else if (w.CrewOrderNow == CrewOrder.Ore && w.CrewVeinCuts > 0)
                crewCaption.text = ColonyText("광맥 연쇄  ", "Seam cuts  ", "連鎖採掘  ") + w.CrewVeinCuts;
            else if (crewOldRelays != w.CrewRelayCount && Time.unscaledTime >= nextRelayNews)
            {
                // Coalesce repeated handoffs at the same cadence as shortcut reports.
                // At high speed a notification for each load hid the crew status indefinitely.
                crewOldRelays = w.CrewRelayCount;
                crewCaption.text = crewNews = ColonyText("짐꾼 인계  ", "Handoffs  ", "荷渡し  ") +
                    crewOldRelays.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                crewNotice = 2;
                nextRelayNews = Time.unscaledTime + 18;
            }
            else if (crewHeadcount < 4 && !w.DispatchOnly)
                milestone = true;
            else if (crewHeadcount < 4)
                crewCaption.text = ColonyText("인부 지시", "Crew orders", "作業指示");
            else
                crewCaption.text = ColonyText("인부 ", "Crew ", "作業員 ") + crewHeadcount +
                    ColonyText("   ·   짐꾼 ", "   ·   Carriers ", "   ·   運搬係 ") + w.CrewCarrierCount;
            RefreshCrosscut();
            // A first crossing may have taken the caption on this very tick.
            bool showUnlock = milestone && crewNotice <= 0;
            if (crewMilestone.gameObject.activeSelf != showUnlock) crewMilestone.gameObject.SetActive(showUnlock);
            if (crewCaption.gameObject.activeSelf == showUnlock) crewCaption.gameObject.SetActive(!showUnlock);
        }
    }
}
