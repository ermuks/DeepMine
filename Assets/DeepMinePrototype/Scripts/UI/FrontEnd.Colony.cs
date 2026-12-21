using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private RectTransform colonyTab, colonyBoard, shortcutLegend;
        private UiKit.UiButton colonyPass;
        private PassageVisit shownPass;
        private ColonyChart colonyChart;
        private ColonyStageArt colonyArt;
        private Text colonyHaulLine, colonyOpeningLine, colonyHint;
        private Text colonyTitle, shortcutCount;
        private UiTip layerSupplyTip;
        private int shownDigBoost = -1;
        private bool showDeepHelp;
        private int shownRelayProgress = -1, shownRelayFrom, shownRelayTo, shownArrivals;
        private string relayRoute, relayCaption, relayArrival, relayReadout;
        private bool ReportingRelay => shownRelayProgress >= 0 || shownArrivals > 0;
        private int shownShortcutTrips = -1, shownShortcutCarts = -1;
        private double shownHaulSaving = -1;
        private int colonyShownPasses, colonyShownDepth, colonyShownBonus;
        private int colonyShownHauls = -1, colonyShownOpenings = -1, colonyShownMeters = -1, colonyHintState = -1;
        private float colonyPoll;
        private UiKit.UiButton signShop, signAction;
        private CrewSignArea signArea;
        private RectTransform signHelp;
        private int signActionState=-1;
        private long signTargetX,signTargetY;
        private bool signAim;
        internal bool PlacingCrewSign { get; private set; }

        private string SignAdvice() => ColonyText("인부만 반경 1.25 m를 우회합니다. 회수해 다시 쓸 수 있어요.",
            "Only crew avoid the 1.25 m radius. Pick up the sign to reuse it.",
            "作業員だけが半径1.25 mを迂回します。回収して再設置できます。");

        private void BuildCrewSignShop(RectTransform parent,float x)
        {
            string label=ColonyText("진입 금지 팻말","Crew barrier","立入禁止の看板");
            string owned=ColonyText("팻말 보유 중","Sign owned","看板を所持");
            signShop=UiKit.Button(parent,UiKit.Ic("warning"),
                w.SignOwned ? owned : label+"  "+UiFmt.Money(w.SignCostCents),Theme.F18,ButtonKind.Light,()=>
            {
                if(!w.BuySign()) return;
                signShop.SetText(owned);
                signShop.SetInteractable(false);
                SaveWorkshop();
                RefreshSkillWeb();
                MineAudio.Cue("upgrade");
            },false);
            signShop.Rt.name="Buy crew sign";
            UiKit.TopLeft(signShop.Rt,x,11,296,48);
            MineArt.ShiftButton(signShop);
            signShop.Tip(label,null,SignAdvice());
        }

        private bool SignFieldReady => w.SignOwned && !w.DispatchOnly && !w.ReturningToPost &&
            w.StagePhase==StagePhase.Running && !stageBusy && !Commuting && !StagePageOpen &&
            !host.MenuOpen && !SystemOpen && !ConfirmOpen && !ColonyMapOpen && hud.Panels.Open==PanelId.None;

        internal void CancelCrewSign()
        {
            if(PlacingCrewSign && host is GameBootstrap game) game.CancelSignGesture();
            signAim=false;
            PlacingCrewSign=false;
        }

        private void ToggleCrewSign()
        {
            if(!SignFieldReady) return;
            if(PlacingCrewSign) { CancelCrewSign(); return; }
            if(w.SignPlaced)
            {
                if(w.RemoveSign()) MineAudio.Cue("back");
                return;
            }
            PlacingCrewSign=true;
            signAim=false;
        }

        internal void AimCrewSign(long x,long y,bool inMine)
        {
            signTargetX=x;
            signTargetY=y;
            signAim=inMine;
        }

        private bool ClearSignSite(long x,long y) => host is GameBootstrap game &&
            game.TerrainView!=null && game.TerrainView.CanShowClue(x,y) && w.CanPlaceSign(x,y);

        internal void PlaceCrewSign(long x,long y)
        {
            if(!PlacingCrewSign || !SignFieldReady) return;
            if(!ClearSignSite(x,y) || !w.PlaceSign(x,y)) { MineAudio.Cue("reject"); return; }
            CancelCrewSign();
            MineAudio.Cue("open");
        }

        private void TickCrewSign(bool visible)
        {
            bool show=visible && SignFieldReady;
            if(!show) CancelCrewSign();
            if(signAction==null)
            {
                if(!show) return;
                signAction=UiKit.Button(layer,UiKit.Ic("warning"),"",Theme.F18,ButtonKind.Secondary,ToggleCrewSign,false);
                signAction.Rt.name="Crew sign";
                MineArt.ShiftButton(signAction);
                UiKit.Place(signAction.Rt,Vector2.one,Vector2.one,Vector2.one,
                    new Vector2(-Theme.Edge,-Theme.Edge-BookHeight-MapHeight-2*QuickGap),new Vector2(QuickWidth,MapHeight));
                signAction.Tip(ColonyText("진입 금지 팻말","Crew barrier","立入禁止の看板"),null,SignAdvice());
                signHelp=UiKit.Rect("Crew sign controls",layer);
                UiKit.Place(signHelp,Vector2.one,Vector2.one,Vector2.one,
                    new Vector2(-Theme.Edge,-Theme.Edge-BookHeight-2*MapHeight-3*QuickGap),new Vector2(344,66));
                MineArt.ShiftPlate(signHelp);
                signHelp.gameObject.AddComponent<CanvasGroup>().blocksRaycasts=false;
                var text=UiKit.Label(signHelp,ColonyText("거점에서 1.75 m 떨어진 빈 곳 클릭\n인부만 우회 · 우클릭 / Esc 취소",
                    "Click open ground 1.75 m from a post\nCrew only · Right-click / Esc cancels",
                    "拠点から1.75 m離れた空間をクリック\n作業員のみ迂回 · 右クリック / Escで中止"),
                    Theme.F15,Theme.Bone,TextAnchor.MiddleCenter);
                UiKit.Stretch(text.rectTransform,4,4,2,2);
                var area=UiKit.Rect("Crew sign perimeter",hud.WorldLayer);
                UiKit.Place(area,Vector2.zero,Vector2.zero,Vector2.one*.5f,Vector2.zero,Vector2.one);
                signArea=area.gameObject.AddComponent<CrewSignArea>();
                signArea.raycastTarget=false;
            }
            if(signAction.Rt.gameObject.activeSelf!=show) signAction.Rt.gameObject.SetActive(show);
            if(signHelp.gameObject.activeSelf!=PlacingCrewSign) signHelp.gameObject.SetActive(PlacingCrewSign);
            int state=PlacingCrewSign ? 1 : w.SignPlaced ? 2 : 0;
            if(state!=signActionState)
            {
                signActionState=state;
                signAction.SetText(PlacingCrewSign ? ColonyText("설치 취소","Cancel","設置中止") :
                    w.SignPlaced ? ColonyText("팻말 회수","Retrieve","看板回収") : ColonyText("팻말 설치","Place sign","看板設置"));
                signAction.SetSelected(PlacingCrewSign,true);
            }
            bool preview=PlacingCrewSign && signAim && ClearSignSite(signTargetX,signTargetY);
            bool draw=show && (w.SignPlaced || preview);
            if(signArea.gameObject.activeSelf!=draw) signArea.gameObject.SetActive(draw);
            if(!draw) return;
            long x=preview ? signTargetX : w.SignX, y=preview ? signTargetY : w.SignY;
            var at=FindPoint(x,y);
            float r=Mathf.Abs(FindPoint(x+w.SignRadiusCells,y).x-at.x);
            signArea.rectTransform.anchoredPosition=at;
            signArea.rectTransform.sizeDelta=Vector2.one*Mathf.Round(r*2);
            signArea.color=preview ? Theme.Positive : Theme.Danger;
        }

        public bool ColonyMapOpen => colonyBoard != null && colonyBoard.gameObject.activeInHierarchy;
        public RectTransform ColonyButtonRect => colonyTab != null && colonyTab.gameObject.activeInHierarchy ? colonyTab : null;
        public RectTransform ColonyChartRect => ColonyMapOpen ? colonyChart.Plot : null;

        // Cumulative worker time at the ordinary loaded pace on the same
        // ground. Do not imply the trip shortened the player's clock.
        private string HaulSaving()
        {
            double seconds = w.ExpressSecondsSaved;
            if (seconds <= 0) return ColonyText("0초", "0s", "0秒");
            if (seconds < .1) return ColonyText("0.1초 미만", "under 0.1s", "0.1秒未満");
            double scale = seconds >= 3600 ? 3600 : seconds >= 60 ? 60 : 1;
            string unit = scale == 3600 ? ColonyText("시간", "h", "時間")
                : scale == 60 ? ColonyText("분", "min", "分") : ColonyText("초", "s", "秒");
            return (Math.Floor(seconds / scale * 10) / 10).ToString("0.#", CultureInfo.InvariantCulture) + unit;
        }

        private void RefreshShortcutTab()
        {
            int trips = w.ContinuousMining ? w.ExpressTrips : 0;
            int boost = w.ContinuousMining ? w.ExpressDigPercent : 0;
            bool deep = w.ContinuousMining && w.StageBaseDepth >= 300;
            bool sled = deep && w.RelayActive;
            int progress = sled ? Mathf.Clamp((int)(100 * w.RelayProgress), 0, 99) : -1;
            int arrivals = deep && colonyArt.ShowingDelivery ? w.RelayLoads : 0;
            int from = sled || arrivals > 0 ? w.RelayFromDepth : 0;
            int to = sled || arrivals > 0 ? (int)w.StageBaseDepth : 0;
            bool changedRoute = (shownRelayProgress >= 0) != sled || shownRelayFrom != from ||
                shownRelayTo != to || shownArrivals != arrivals;
            if (shownShortcutTrips == trips && shownDigBoost == boost && deep == showDeepHelp &&
                !changedRoute && shownRelayProgress == progress) return;
            shownRelayProgress = progress;
            shownRelayFrom = from;
            shownRelayTo = to;
            shownArrivals = arrivals;
            if (changedRoute) colonyPoll = 0;
            bool show = trips > 0 || boost > 0 || ReportingRelay;
            if (show != shortcutCount.gameObject.activeSelf)
            {
                UiKit.TopLeft(colonyTitle.rectTransform, 52, show ? 2 : 0, QuickWidth-60,
                    show ? 23 : MapHeight);
                shortcutCount.gameObject.SetActive(show);
            }
            shownShortcutTrips = trips;
            // The delivery counter spans depots. The speed gain does not.
            if (shownDigBoost != boost || deep != showDeepHelp || changedRoute)
            {
                shownDigBoost = boost;
                showDeepHelp = deep;
                if (w.ContinuousMining)
                {
                    string tip = ReportingRelay
                        ? ColonyText("위쪽 거점의 썰매가 내가 뚫은 지름길로 보급품을 날라요. 이 거점의 인부 납품과 합쳐 채굴 속도가 최대 두 배까지 올라요.",
                            "A sled from the previous post reuses your shortcut. Sled and crew deliveries together can double digging speed in this layer.",
                            "前の拠点のそりが、掘った近道で物資を運びます。作業員の納品分と合わせて採掘速度が最大2倍になります。")
                        : deep ? ColonyText("두 갱도를 직접 이으세요. 그 길로 이 거점에 납품하면 인부의 채굴 속도가 올라요. 다음 거점까지 최대 두 배예요.",
                            "Connect two tunnels. Deliveries through your link speed up crew digging, up to twice as fast until the next post.",
                            "坑道をつなぎ、この拠点へ近道で納品すると、次の拠点まで採掘速度が最大2倍になります。")
                        : ColonyText("두 갱도 사이를 직접 파서 이으세요. 짐을 실은 인부와 수레가 더 빨리 움직여요.",
                            "Dig through the wall between two tunnels. Loaded miners and carts travel faster through your shortcut.",
                            "坑道の間を掘ってつなぐと、荷物を運ぶ作業員とトロッコが速くなります。");
                    layerSupplyTip = UiTip.Set(colonyTab.gameObject,
                        ColonyText("갱도 지도 · 지름길", "Mine map · Shortcuts", "坑道地図 · 近道"), null, tip);
                }
                if (boost > 0)
                {
                    string gain = " +" + boost + "%";
                    string layerDigCaption = ColonyText("현재 지층 · 인부 채굴 속도", "This layer · Crew dig speed",
                        "この地層 · 作業員の採掘速度") + gain;
                    shortcutCount.text = ColonyText("인부 채굴", "Crew dig", "作業員採掘") + gain;
                    layerSupplyTip.SetStatus(null, layerDigCaption, ColonyChart.ExpressInk);
                }
                else
                {
                    layerSupplyTip?.SetStatus(null, null, ColonyChart.ExpressInk);
                }
                if (ReportingRelay)
                {
                    string route = from + " m → " + to + " m";
                    relayRoute = ColonyText("내 지름길  ", "My shortcut  ", "自分の近道  ") + route;
                    relayCaption = ColonyText("지름길 보급  ", "Supplies  ", "近道で補給  ") + route;
                    relayArrival = ColonyText("보급 도착", "Delivered", "補給到着") +
                        (boost > 0 ? ColonyText(" · 인부 채굴 +", " · Crew dig +", " · 採掘 +") + boost + "%" : "");
                }
            }
            // The existing second line is the only field readout while the
            // sled travels. The map and tooltip keep the route and bonus.
            if (sled)
            {
                relayReadout = ColonyText("보급 썰매 ", "Supply sled ", "補給そり ") + progress + "%";
                shortcutCount.text = relayReadout;
                return;
            }
            if (boost > 0) return;
            if (trips <= 0) return;
            string n = UiFmt.Count(trips);
            shortcutCount.text = ColonyText("지름길 " + n + "회", "Shortcuts " + n, "近道 " + n + "回");
        }

        private void TickColonyView(float dt)
        {
            if (colonyTab == null)
            {
                var tab = UiKit.Blank(layer, ButtonKind.Secondary, ToggleColonyMap);
                colonyTab = tab.Rt;
                colonyTab.name = "ColonyButton";
                // Keep the two optional reference views together. The left
                // edge below the wallet is also used by contextual hints.
                ReferenceButton(tab, UiKit.Ic("map"), BookHeight + QuickGap, MapHeight);
                colonyTitle = UiKit.Line(colonyTab, ColonyText("지도", "Map", "地図"),
                    Theme.F18, UiKit.ActionInk, TextAnchor.MiddleLeft);
                UiKit.TopLeft(colonyTitle.rectTransform, 52, 0, QuickWidth-60, MapHeight);
                var more = UiKit.Icon(colonyTitle.transform, UiKit.Ic("chevron_right"), 18, UiKit.ActionInk);
                UiKit.Center(more.rectTransform, 52, 0, 18, 18);
                shortcutCount = UiKit.Line(colonyTab, "", Theme.F15, UiKit.ActionDetail, TextAnchor.MiddleLeft);
                shortcutCount.name = "Loaded shortcut trips";
                UiKit.TopLeft(shortcutCount.rectTransform, 52, 24, QuickWidth-60, 20);
                shortcutCount.gameObject.SetActive(false);
                colonyArt = hud.WorldLayer.gameObject.AddComponent<ColonyStageArt>();
                colonyArt.Init(host);
            }
            bool mine = w.StagePhase == StagePhase.Running && !host.MenuOpen && !stageBusy;
            colonyArt.Draw(mine);
            bool visible = !stageBusy && !StagePageOpen && !host.MenuOpen && !SystemOpen && !ConfirmOpen &&
                hud.Panels.Open == PanelId.None && (stripOn || StageHubOpen);
            TickCrewSign(visible);
            if (colonyTab.gameObject.activeSelf != visible) colonyTab.gameObject.SetActive(visible);
            if (!visible)
            {
                if (ColonyMapOpen) CloseColonyMap();
                return;
            }
            RefreshShortcutTab();
            if (!ColonyMapOpen) return;
            if (shortcutLegend.gameObject.activeSelf != (shownShortcutTrips > 0))
                shortcutLegend.gameObject.SetActive(shownShortcutTrips > 0);
            if (colonyPass.Rt.gameObject.activeSelf != (w.LatestPassage != null))
                colonyPass.Rt.gameObject.SetActive(w.LatestPassage != null);
            float top = !StageHubOpen ? 158 : (hud.LogicalSize.x - HubActionWidth) * .5f < 588 ? 280 : 164;
            float height = Mathf.Clamp(hud.LogicalSize.y - top - (StageHubOpen ? 44 : 138), 440, 760);
            if (colonyBoard.sizeDelta.y != height || colonyBoard.anchoredPosition.y != -top)
                UiKit.TopLeft(colonyBoard, Theme.Edge, top, 552, height);
            colonyChart.Tick(dt);
            if (shownPass != colonyChart.InspectingPass)
            {
                shownPass = colonyChart.InspectingPass;
                colonyPass.SetSelected(shownPass != null);
                colonyHintState = -1;
                colonyPoll = 0;
                if (shownPass != null)
                {
                    string name = ColonyText("인부", "Miner", "作業員") + " " + shownPass.WorkerId;
                    foreach (var worker in w.Crew.Workers)
                        if (worker.Id == shownPass.WorkerId && !string.IsNullOrEmpty(worker.Name(loc.IsKorean)))
                        { name = worker.Name(loc.IsKorean); break; }
                    var depth = UiFmt.Length(Math.Max(0d, -shownPass.Y));
                    colonyHint.color = Theme.Positive;
                    colonyHint.text = ColonyText(
                        "내가 연 길 첫 통과  ·  " + name + "  ·  " + depth,
                        "First loaded crossing  ·  " + name + "  ·  " + depth,
                        "開いた道  ·  " + name + "の初通行  ·  " + depth);
                }
            }
            colonyPoll -= dt;
            if (colonyPoll > 0f) return;
            colonyPoll = .25f;
            int meters = (int)w.ColonyMeters;
            bool first = colonyShownHauls < 0;
            if (ReportingRelay)
            {
                colonyShownHauls = -1;
                colonyHaulLine.color = ColonyChart.ExpressInk;
                colonyHaulLine.text = relayRoute;
                colonyOpeningLine.text = shownArrivals > 0
                    ? ColonyText("보급 도착 " + shownArrivals + "회", "Delivered " + shownArrivals, "補給到着 " + shownArrivals + "回")
                    : relayReadout;
            }
            else if (w.ColonyHauls != colonyShownHauls || meters != colonyShownMeters)
            {
                colonyHaulLine.color = Theme.Bone;
                colonyShownHauls = w.ColonyHauls;
                colonyShownMeters = meters;
                string distance = meters >= 1000
                    ? (meters * .001).ToString("0.0", CultureInfo.InvariantCulture) + " km" : meters + " m";
                colonyHaulLine.text = ColonyText("운반 ", "Hauls ", "運搬 ") + w.ColonyHauls.ToString("N0", CultureInfo.InvariantCulture)
                    + ColonyText("회", "", "回") + "   " + distance;
            }
            if (!ReportingRelay && (first || w.PassageCount != colonyShownOpenings))
            {
                colonyShownOpenings = w.PassageCount;
                // One count per new shortcut used under load. Later trips
                // through the same opening belong to the traffic row below.
                colonyOpeningLine.text = w.ContinuousMining
                    ? ColonyText("지름길 첫 통과 ", "New shortcuts ", "近道の初通過 ") + colonyShownOpenings
                    : ColonyText("첫 통과 ", "First hauls ", "初通過 ") + colonyShownOpenings;
                if (w.ContinuousMining && colonyOpeningLine.preferredWidth>colonyOpeningLine.rectTransform.rect.width)
                    colonyOpeningLine.text = ColonyText("지름길 ", "Shortcuts ", "近道 ") + colonyShownOpenings;
            }
            if (shownPass != null) return;
            if (colonyChart.InspectRoad(out var road))
            {
                int depth = Math.Max(0, -road.Row);
                // The winch's gain depends on the worker, depth and cargo. A
                // generic traffic-tier percentage would be misleading here.
                int bonus = road.Winch ? -1 : w.LoadedSpeedBonus(road);
                if (colonyHintState != 0 || colonyShownDepth != depth ||
                    colonyShownPasses != road.Traffic || colonyShownBonus != bonus)
                {
                    colonyHintState = 0;
                    colonyShownDepth = depth;
                    colonyShownPasses = road.Traffic;
                    colonyShownBonus = bonus;
                    colonyHint.color = road.Winch ? (Color)ColonyChart.ExpressInk : Theme.Amber;
                    colonyHint.text = depth + " m   " + road.Traffic + ColonyText("회 통과", " passes", "回通過") +
                        (road.Winch ? ColonyText("   지름길 · 운반 가속", "   Shortcut · Faster hauling", "   近道 · 運搬加速") :
                         bonus > 0 ? ColonyText("   운반 속도 +", "   Loaded speed +", "   運搬速度 +") + bonus + "%" : "");
                }
            }
            else if (shownShortcutTrips > 0)
            {
                // Reuse the idle hint row. Inspection and hover retain priority,
                // so the chart never shrinks and the map never steals focus.
                if (colonyHintState == 3 && colonyShownPasses == shownShortcutTrips &&
                    shownShortcutCarts == w.ExpressCartTrips && shownHaulSaving == w.ExpressSecondsSaved) return;
                colonyHintState = 3;
                colonyShownPasses = shownShortcutTrips;
                shownShortcutCarts = w.ExpressCartTrips;
                shownHaulSaving = w.ExpressSecondsSaved;
                string trips = UiFmt.Count(shownShortcutTrips), carts = UiFmt.Count(shownShortcutCarts);
                string saved = HaulSaving();
                colonyHint.color = ColonyChart.ExpressInk;
                // A zero cart count distinguishes visits on foot from loaded cart trips.
                colonyHint.text = ColonyText(
                    "지름길 " + trips + "회  ·  수레 " + carts + "회  ·  운반 시간 " + saved + " 절약",
                    "Shortcuts " + trips + "  ·  By cart " + carts + "  ·  Haul time saved " + saved,
                    "近道 " + trips + "回  ·  トロッコ " + carts + "回  ·  運搬時間を" + saved + "短縮");
            }
            else if (w.ContinuousMining && w.PassageOpenings>0 && w.PassageCount==0)
            {
                // A cut only opens a possible route. An empty crossing does
                // not establish a shortcut or promise the crew will use it.
                if (colonyHintState==4) return;
                colonyHintState=4;
                colonyHint.color=Theme.Mid;
                colonyHint.text=ColonyText("짐 든 인부가 통과하면 지름길 등록",
                    "A loaded worker must cross to log a shortcut",
                    "荷物を運ぶ作業員が通ると近道に登録");
            }
            else if (w.ColonyMeters<=0)
            {
                if (colonyHintState==2) return;
                colonyHintState=2;
                colonyHint.color=Theme.Mid;
                colonyHint.text=ColonyText("광물을 운반하면 경로 표시",
                    "Haul ore to trace a route", "鉱石を運ぶと経路を表示");
            }
            else if (colonyHintState != 1)
            {
                colonyHintState = 1;
                colonyHint.color = Theme.Mid;
                colonyHint.text = w.ContinuousMining
                    ? ColonyText("갱도를 이어 지름길 열기  ·  마우스를 올려 통과 횟수 확인",
                        "Link tunnels for a shortcut  ·  Hover for trips",
                        "坑道をつないで近道に  ·  カーソルで通過回数を確認")
                    : ColonyText("길에 마우스를 올려 통과 횟수 확인",
                        "Hover over a route for trips", "道にカーソルを合わせて通過回数を確認");
            }
        }

        public void CloseColonyMap()
        {
            if (colonyBoard != null) colonyBoard.gameObject.SetActive(false);
        }

        public void ToggleColonyMap()
        {
            if (ColonyMapOpen) { StageBack(); return; }
            if (ColonyButtonRect == null || StagePageOpen || host.MenuOpen || SystemOpen || ConfirmOpen) return;
            if (colonyBoard == null)
            {
                BuildColonyMap();
                colonyChart.Fit();
            }
            colonyBoard.SetAsLastSibling();
            colonyBoard.gameObject.SetActive(true);
            MineAudio.Cue("atlas");
            colonyPoll = 0;
        }

        private void BuildColonyMap()
        {
            colonyBoard = UiKit.Rect("ColonyMap", layer);
            UiKit.TopLeft(colonyBoard, Theme.Edge, 142, 552, 620);
            UiKit.OwnCanvas(colonyBoard, true);
            var cover = UiKit.Flat("Paper", colonyBoard, Color.clear);
            cover.raycastTarget = true;
            UiKit.Stretch(cover.rectTransform, 0, 0, 0, 0);
            MineArt.WindowPlate(colonyBoard);
            string title = ColonyText("갱도 지도", "Mine map", "坑道地図");
            var heading = UiKit.Line(colonyBoard, title, Theme.F24, Theme.Bone, TextAnchor.MiddleLeft);
            UiKit.TopLeft(heading.rectTransform, 22, 15, 144, 42);
            colonyPass = UiKit.Button(colonyBoard, null, ColonyText("첫 통과", "1st pass", "初通行"),
                Theme.F15, ButtonKind.Secondary, () => colonyChart.FocusPass());
            colonyPass.Rt.name = "Colony_Passage";
            MineArt.ShiftButton(colonyPass);
            UiKit.TopLeft(colonyPass.Rt, 166, 14, 104, 44);
            colonyPass.Tip(ColonyText("직접 뚫은 길", "Your opening", "自分で開いた道"), null,
                ColonyText("최근에 연 길을 짐을 든 인부가 처음 통과한 구간입니다.",
                    "Inspect the first loaded crossing of a passage you dug.",
                    "自分で開いた道を荷物を運ぶ仲間が初めて通った場所を表示します。"));
            colonyPass.Rt.gameObject.SetActive(w.LatestPassage != null);
            var picture = UiKit.Rect("ColonyChart", colonyBoard);
            UiKit.Stretch(picture, 16, 120, 16, 72);
            UiKit.OwnCanvas(picture, true);
            picture.gameObject.AddComponent<RectMask2D>();
            colonyChart = picture.gameObject.AddComponent<ColonyChart>();
            colonyChart.Init(host, hud, colonyArt);
            void Tool(int slot, string icon, UnityEngine.Events.UnityAction action)
            {
                var b = UiKit.IconButton(colonyBoard, UiKit.Ic(icon == "close" ? "window_close" : icon), 44, ButtonKind.Secondary, action);
                b.Rt.name = "Colony_" + icon;
                MineArt.ShiftButton(b);
                UiKit.TopLeft(b.Rt, 280 + slot * 52, 14, 44, 44);
                if (icon == "crew")
                    b.Tip(ColonyText("운반 따라가기", "Watch carriers", "運搬を追う"), null,
                        ColonyText("다시 누르면 다음 인부를 따라갑니다", "Press again to follow the next worker", "もう一度押すと次の作業員を追います"));
                else if (icon == "fit") b.Tip(loc.T("map.fit"), null, loc.T("map.fit_tip"));
            }
            Tool(0, "fit", colonyChart.Fit);
            Tool(1, "crew", colonyChart.FocusMine);
            Tool(2, "minus", () => colonyChart.Zoom(.67, Vector2.one * .5f));
            Tool(3, "plus", () => colonyChart.Zoom(1.5, Vector2.one * .5f));
            Tool(4, "close", () => StageBack());
            Text Footer(string label, Color color, float x, float y, float width, int font = Theme.F15)
            {
                var line = UiKit.Line(colonyBoard, label, font, color, TextAnchor.MiddleLeft);
                UiKit.BottomStrip(line.rectTransform, x, 552 - width - x, y, 28);
                return line;
            }
            colonyHaulLine = Footer("", Theme.Bone, 22, 79, 330, Theme.F18);
            colonyOpeningLine = Footer("", Theme.Amber, 352, 79, 180, Theme.F18);
            colonyHaulLine.name = "Haul route";
            colonyOpeningLine.name = "Haul status";
            colonyHint = Footer("", Theme.Mid, 22, 46, 508);
            colonyHint.name = "Route details";
            void Key(int x, int width, Color color, string label)
            {
                var dot = UiKit.Flat("Key", colonyBoard, color);
                dot.raycastTarget = false;
                UiKit.BottomStrip(dot.rectTransform, x, 552 - x - 10, 24, 10);
                Footer(label, color, x + 16, 15, width - 20);
            }
            Key(22, 60, Theme.Positive, ColonyText("나", "Me", "自分"));
            Key(82, 94, Theme.Bone, ColonyText("인부", "Workers", "作業員"));
            Key(176, 88, Theme.Amber, ColonyText("운반 중", "Loaded", "運搬中"));
            Key(264, 94, Theme.Info, ColonyText("짐꾼", "Porter", "運び役"));
            Key(358, 68, Theme.ModeArea, ColonyText("거점", "Post", "拠点"));
            shortcutLegend = UiKit.Rect("Shortcut key", colonyBoard);
            UiKit.BottomStrip(shortcutLegend, 426, 18, 15, 28);
            var rail = UiKit.Flat("Haul rail", shortcutLegend, ColonyChart.ExpressInk);
            rail.raycastTarget = false;
            UiKit.TopLeft(rail.rectTransform, 0, 12, 16, 4);
            var key = UiKit.Line(shortcutLegend, ColonyText("지름길", "Shortcut", "近道"),
                Theme.F15, ColonyChart.ExpressInk, TextAnchor.MiddleLeft);
            UiKit.Stretch(key.rectTransform, 22, 0, 0, 0);
            shortcutLegend.gameObject.SetActive(w.ExpressTrips > 0);
        }
    }

    // The boundary follows world metres. A small fixed-size plate stays
    // identifiable at both ends of the zoom range without blocking clicks.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CrewSignArea : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float radius=rectTransform.rect.width*.5f;
            if(radius<1) return;
            int n=8*Mathf.Clamp(Mathf.RoundToInt(radius*.14f),8,128);
            var tint=color;
            tint.a=.016f;
            void Add(Vector2 p,Color c) => vh.AddVert(p,c,Vector2.zero);
            Add(Vector2.zero,tint);
            for(int i=0;i<=n;i++)
            {
                float a=i*Mathf.PI*2/n;
                var v=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                int k=vh.currentVertCount;
                Add(v*radius,tint);
                Add(v*(radius-1.5f),color);
                Add(v*(radius+1.5f),color);
                if(i==0) continue;
                vh.AddTriangle(0,k,k-3);
                if((i/4)%2==0) continue;
                vh.AddTriangle(k-2,k+1,k+2);
                vh.AddTriangle(k-2,k+2,k-1);
            }
            void Box(float x,float y,float w,float h,Color ink)
            {
                int i=vh.currentVertCount;
                Add(new Vector2(x,y),ink); Add(new Vector2(x,y+h),ink);
                Add(new Vector2(x+w,y+h),ink); Add(new Vector2(x+w,y),ink);
                vh.AddTriangle(i,i+1,i+2); vh.AddTriangle(i,i+2,i+3);
            }
            Box(-8,-2,16,4,Theme.Ink900Solid);
            Box(-4,0,8,18,Theme.Ink900Solid);
            Box(-2,2,4,14,Theme.Amber);
            Box(-18,14,36,22,Theme.Ink900Solid);
            Box(-16,12,32,26,Theme.Ink900Solid);
            var board=color==Theme.Danger ? MineArt.Paint(0xc63035) : MineArt.Paint(0x298365);
            Box(-16,16,32,18,board);
            Box(-14,14,28,22,board);
            Box(-14,32,28,2,Theme.Bone);
            Box(-14,22,2,2,Theme.Amber);
            Box(12,22,2,2,Theme.Amber);
            Box(-10,22,20,6,Theme.Ink900Solid);
            Box(-10,24,20,4,Theme.Bone);
        }
    }

    /// <summary>
    /// A live cutaway with two draw rates. The terrain bitmap polls changed chunks,
    /// while the crew and viewport share one small, independently moving UI mesh.
    /// </summary>
    internal sealed class ColonyChart : MonoBehaviour, IPointerClickHandler, IDragHandler, IScrollHandler,
        IPointerMoveHandler, IPointerExitHandler
    {
        internal static readonly Color32 ExpressInk = new Color32(111, 242, 234, 255);
        private IGameUiHost host;
        private HudController hud;
        private GameWorld w;
        private RawImage map;
        private Texture2D paper;
        private Color32[] pixels;
        private ColonyMarkers markers;
        private Text[] depotRows;
        private int[] depotTotals;
        private Text aspect;
        private Text recentStrike;
        private RectTransform controls;
        private ColonyStageArt history;
        private int stretch = 1;
        private bool autoFit, redraw;
        private Agent tracked;
        private bool hovering;
        private Vector2 pointer;
        private double cx, cy, scale;
        private long terrainVersion = -1;
        private int routeVersion = -1;
        private float timer;
        private int width, height;
        internal RectTransform Plot => (RectTransform)transform;
        internal double X0 => cx - width * .5 / (scale * stretch);
        internal double Y0 => cy - height * .5 / scale;
        internal double PixelsPerMeter => scale * 2;
        internal double PixelsPerMeterX => PixelsPerMeter * stretch;
        internal bool IndexShown => autoFit && w.ColonyStationCount > 0;
        internal bool ShowingDelivery => history.ShowingDelivery;
        private bool Recent => history.HasPlayerStrike && history.StrikeRun == w.StageRuns &&
            history.StrikeStage == w.StageNumber;

        internal void Init(IGameUiHost h, HudController owner, ColonyStageArt art)
        {
            host = h;
            w = h.World;
            hud = owner;
            history = art;
            map = UiKit.Rect("Excavation", Plot).gameObject.AddComponent<RawImage>();
            UiKit.Stretch(map.rectTransform, 0, 0, 0, 0);
            var traffic = UiKit.Rect("Live traffic", Plot);
            traffic.gameObject.AddComponent<CanvasRenderer>();
            markers = traffic.gameObject.AddComponent<ColonyMarkers>();
            UiKit.Stretch(markers.rectTransform, 0, 0, 0, 0);
            markers.raycastTarget = false;
            markers.Init(this, host);
            depotRows = new Text[w.FinalStageNumber];
            depotTotals = new int[depotRows.Length];
            for (int i = 0; i < depotRows.Length; ++i)
            {
                var row = UiKit.Line(Plot, "", Theme.F15, Theme.ModeArea, TextAnchor.MiddleLeft);
                row.name = "Depot " + i;
                row.raycastTarget = false;
                row.gameObject.SetActive(false);
                depotRows[i] = row;
            }
            aspect = UiKit.Line(Plot, "", Theme.F15, Theme.Mid, TextAnchor.MiddleRight);
            aspect.raycastTarget = false;
            UiKit.TopStrip(aspect.rectTransform, 132, 8, 6, 24);
            bool ko = w.Defs.Loc.IsKorean, ja = w.Defs.Loc.Current == Language.Japanese;
            recentStrike = UiKit.Line(Plot, ko ? "최근 채굴" : ja ? "直近の採掘" : "Last strike",
                Theme.F15, Theme.Amber, TextAnchor.MiddleCenter);
            recentStrike.name = "Last strike";
            recentStrike.gameObject.SetActive(false);
            var backdrop = UiKit.Flat("Chart controls", Plot, Theme.Ink900Solid);
            backdrop.raycastTarget = false;
            controls = backdrop.rectTransform;
            UiKit.BottomStrip(controls, 8, 8, 8, 34);
            var help = UiKit.Line(controls, ko ? "휠 확대   ·   드래그 이동   ·   클릭으로 위치 보기" :
                ja ? "ホイールで拡大   ·   ドラッグで移動   ·   クリックで位置を表示" :
                "Scroll to zoom   ·   Drag to pan   ·   Click to focus",
                Theme.F15, Theme.Mid, TextAnchor.MiddleCenter);
            UiKit.Stretch(help.rectTransform, 0, 0, 0, 0);
        }

        private void OnDestroy() { if (paper != null) Destroy(paper); }
        private void OnDisable() { hovering = false; }

        public void OnPointerMove(PointerEventData e)
        {
            hovering = true;
            pointer = Relative(e);
        }

        public void OnPointerExit(PointerEventData e) => hovering = false;

        internal bool InspectRoad(out GameWorld.ColonyTile road)
        {
            road = null;
            if (!hovering || scale <= 0 || (IndexShown && pointer.x * Plot.rect.width < 126)) return false;
            double x = X0 + pointer.x * width / (scale * stretch);
            double y = Y0 + pointer.y * height / scale - .25;
            int col = (int)Math.Floor(x), row = (int)Math.Floor(y);
            // A few pixels of forgiveness at overview scale. Choose the nearest
            // sampled route, never a made-up average of several lanes.
            int r = Math.Min(8, (int)Math.Ceiling(8 / PixelsPerMeter));
            double best = 64;
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    var tile = w.ColonyAt(col + dx, row + dy);
                    if (tile == null || tile.Traffic == 0) continue;
                    double u = (tile.Mx - x) * PixelsPerMeterX, v = (tile.My - y) * PixelsPerMeter;
                    double d = u * u + v * v;
                    if (d >= best && (dx != 0 || dy != 0 || road != null)) continue;
                    best = Math.Min(best, d);
                    road = tile;
                }
            return road != null;
        }

        internal void Fit()
        {
            InspectingPass = null;
            tracked = null;
            autoFit = true;
            redraw = true;
        }

        private void FrameMine()
        {
            double unit = WorldConstants.ChunkSize * WorldConstants.CellSize;
            var t = w.Terrain;
            if (Recent && w.ColonyStationCount == 0 && w.StageNumber == 1)
            {
                // Zoom the chart around the first cut. Keep the game camera
                // entirely independent and honour any manual chart pan or zoom.
                double min = Math.Min(history.StrikeX, w.Player.Motor.X);
                double max = Math.Max(history.StrikeX, w.Player.Motor.X);
                foreach (var cell in w.ColonyTiles)
                {
                    min = Math.Min(min, cell.Mx);
                    max = Math.Max(max, cell.Mx);
                }
                cx = .5 * (min + max);
                cy = -.5 * w.StageDeepMeters;
                stretch = 1;
                scale = Math.Min(width / (max - min + 1.9), height / (w.StageDeepMeters + 2.2)) * .9;
                return;
            }
            double left = Math.Min(-3.5, t.ModifiedMinChunkX * unit);
            double right = Math.Max(8.0, (t.ModifiedMaxChunkX + 1.0) * unit);
            double bottom = Math.Min(-4.0, Math.Min(-w.StageDeepMeters, t.ModifiedMinChunkY * unit));
            foreach (var site in w.ColonyTiles)
            {
                left = Math.Min(left, site.Mx);
                right = Math.Max(right, site.Mx);
                bottom = Math.Min(bottom, site.My);
            }
            foreach (var depot in w.ColonyDepots)
            {
                left = Math.Min(left, depot.Mx);
                right = Math.Max(right, depot.Mx);
                bottom = Math.Min(bottom, depot.My);
            }
            const double top = 2.6;
            cy = .5 * (bottom + top);
            int gutter = IndexShown ? 64 : 0;
            double fitX = Math.Max(1, width - gutter) / (right - left);
            scale = Math.Min(fitX, height / (top - bottom)) * .88;
            // A kilometre would collapse a 5 m branch to two screen pixels.
            // Label any horizontal exaggeration and return to 1:1 on zoom.
            stretch = 1;
            while (stretch < 8 && fitX / scale > 2.2 * stretch) stretch *= 2;
            cx = .5 * (left + right) - .5 * gutter / (scale * stretch);
        }

        internal void FocusMine()
        {
            var workers = w.Crew.Workers;
            int start = tracked is WorkerAgent previous ? workers.IndexOf(previous) + 1 : 0;
            Agent next = w.Player;
            for (int i = 0; i < workers.Count; ++i)
            {
                var a = workers[(start + i) % workers.Count];
                if (a.StageHidden || a.StageOut || a == tracked) continue;
                if (next == w.Player) next = a;
                if (!a.Backpack.IsEmpty) { next = a; break; }
            }
            Focus(next.Motor.X, next.Motor.Y);
            tracked = next;
        }

        private void Focus(double x, double y)
        {
            InspectingPass = null;
            tracked = null;
            autoFit = false;
            stretch = 1;
            cx = x;
            cy = y;
            scale = Math.Max(scale, Math.Min(width / 27.0, height / 20.0));
            redraw = true;
        }

        internal PassageVisit InspectingPass { get; private set; }

        internal void FocusPass()
        {
            // User request only. Keep this snapshot centred even if another
            // miner opens a different line while the map is being inspected.
            var passage = w.LatestPassage;
            if (passage == null) return;
            if (passage == InspectingPass) { Fit(); return; }
            int[] path = passage.Feet;
            int last = path.Length - 2;
            Focus(.005 * (path[0] + path[last]), .005 * (path[1] + path[last+1]) + .25);
            double dx = Math.Abs(path[last] - path[0]) * .01;
            double dy = Math.Abs(path[last+1] - path[1]) * .01;
            scale = Math.Min(96, Math.Min(width / (dx + 2.5), height / (dy + 1.25)));
            InspectingPass = passage;
        }

        internal void Tick(float dt)
        {
            int nextW = Mathf.Max(8, Mathf.RoundToInt(Plot.rect.width / 2f));
            int nextH = Mathf.Max(8, Mathf.RoundToInt(Plot.rect.height / 2f));
            if (width != nextW || height != nextH)
            {
                width = nextW;
                height = nextH;
                pixels = new Color32[width * height];
                if (paper != null) Destroy(paper);
                paper = new Texture2D(width, height, TextureFormat.RGBA32, false)
                    { name = "Colony cutaway", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                map.texture = paper;
                redraw = true;
            }
            timer -= dt;
            if (tracked != null && timer <= 0)
            {
                if (tracked.StageHidden || tracked.StageOut) Fit();
                else if (Math.Abs(tracked.Motor.X - cx) * scale > width * .18 ||
                         Math.Abs(tracked.Motor.Y - cy) * scale > height * .18)
                {
                    // Only the map follows. A manual camera pan or a mining command
                    // must still work when the selected carrier returns home.
                    cx = tracked.Motor.X;
                    cy = tracked.Motor.Y;
                    redraw = true;
                }
            }
            var t = w.Terrain;
            long version = t.TotalCellsRemoved + (long)t.ContentEpoch * 65537 + t.ModifiedChunkCount;
            if (redraw || timer <= 0 && (version != terrainVersion || routeVersion != w.ColonyRevision))
            {
                terrainVersion = version;
                routeVersion = w.ColonyRevision;
                timer = .24f;
                redraw = false;
                if (autoFit) FrameMine();
                DrawMine();
                PlaceDepots();
            }
            markers.SetVerticesDirty();
        }

        internal bool StrikePoint(out float x, out float y)
        {
            x = (float)Math.Round((history.StrikeX - X0) * PixelsPerMeterX);
            y = (float)Math.Round((history.StrikeY - Y0) * PixelsPerMeter);
            return InspectingPass == null && Recent && x > (IndexShown ? 136 : 10) && x < Plot.rect.width - 10 &&
                y > 10 && y < Plot.rect.height - 10;
        }

        internal float DepotTop(int i)
        {
            // The first five posts are only 50 m apart in total. Give each a
            // separate line even at 1 km, preserving the true marker locations.
            int count = Math.Min(w.ColonyStationCount, depotRows.Length);
            float gap = count <= 1 ? 0 : Mathf.Min(40, (Plot.rect.height - 40) / (count - 1));
            return 20 + i * gap;
        }

        private void PlaceDepots()
        {
            for (int i = 0; i < depotRows.Length; ++i)
            {
                var row = depotRows[i];
                bool show = IndexShown && i < w.ColonyStationCount;
                if (row.gameObject.activeSelf != show) row.gameObject.SetActive(show);
                if (!show) continue;
                var post = w.ColonyDepots[i];
                if (depotTotals[i] != post.Deliveries)
                {
                    string count = w.Defs.Loc.IsKorean ? post.Deliveries + "회" :
                        w.Defs.Loc.Current == Language.Japanese ? post.Deliveries + "回" : "×" + post.Deliveries;
                    row.text = Math.Abs(Math.Round(post.My)).ToString("0", CultureInfo.InvariantCulture) + "m  " + count;
                    depotTotals[i] = post.Deliveries;
                }
                UiKit.TopLeft(row.rectTransform, 10, DepotTop(i) - 12, 115, 24);
            }
            string text = stretch == 1 ? "" : (w.Defs.Loc.IsKorean ? "가로 ×" :
                w.Defs.Loc.Current == Language.Japanese ? "横 ×" : "Width ×") + stretch;
            if (aspect.text != text) aspect.text = text;
            bool tip = w.ColonyStationCount == 0 && w.StageNumber == 1;
            if (controls.gameObject.activeSelf != tip) controls.gameObject.SetActive(tip);
            bool showStrike = StrikePoint(out float x, out float y) && PixelsPerMeter > 14;
            if (recentStrike.gameObject.activeSelf != showStrike) recentStrike.gameObject.SetActive(showStrike);
            if (showStrike)
            {
                float fromTop = Plot.rect.height - y + (y > 98 ? 16 : -44);
                UiKit.TopLeft(recentStrike.rectTransform,
                    Mathf.Clamp(x - 60, IndexShown ? 122 : 0, Math.Max(0, Plot.rect.width - 120)), fromTop, 120, 26);
            }
        }

        private void DrawMine()
        {
            // Read only existing modified chunks. No discovery, streaming or generation
            // happens when someone zooms out to inspect the whole kilometre.
            double left = X0, baseY = Y0;
            int prevBand = int.MinValue;
            var terrain = w.Terrain;
            const int shift = WorldConstants.ChunkShift;
            for (int py = 0; py < height; py++)
            {
                long y = DMath.CellOfMeters(baseY + (py + .5) / scale);
                int offset = py * width;
                Color32 ground = y >= 0 ? new Color32(65, 65, 95, 255) :
                    y < -70000 ? new Color32(44, 32, 57, 255) :
                    y < -30000 ? new Color32(34, 36, 53, 255) : new Color32(36, 32, 45, 255);
                int band = y >= 0 ? 1 : (int)Math.Floor(y / 10000d);
                if (py > 0 && band != prevBand) ground = new Color32(83, 70, 87, 255);
                prevBand = band;
                int lastCol = int.MinValue;
                TerrainChunk chunk = null;
                int by = (int)((y & WorldConstants.ChunkMask) >> WorldConstants.BlockShift);
                for (int px = 0; px < width; px++)
                {
                    pixels[offset + px] = ground;
                    if (y >= 0) continue;
                    long x = DMath.CellOfMeters(left + (px + .5) / (scale * stretch));
                    int col = (int)(x >> shift);
                    if (lastCol != col)
                    {
                        lastCol = col;
                        chunk = terrain.GetChunkOrNull(new ChunkCoord(col, (int)(y >> shift)));
                        if (chunk != null && (!chunk.Modified || !chunk.Loaded)) chunk = null;
                    }
                    if (chunk == null) continue;
                    if (scale > 32)
                    {
                        // At the first cut a single 16 cm block would dwarf
                        // the pickaxe mark. Sample the actual centimetre cells.
                        int offsetInChunk = (int)((y & WorldConstants.ChunkMask) << shift) | (int)(x & WorldConstants.ChunkMask);
                        if (chunk.AllAir || chunk.Cells[offsetInChunk] == WorldConstants.Air)
                            pixels[offset + px] = new Color32(135, 120, 142, 255);
                        continue;
                    }
                    int bx = (int)((x & WorldConstants.ChunkMask) >> WorldConstants.BlockShift);
                    int air = chunk.AllAir ? 256 : chunk.BlockAir[by * WorldConstants.BlocksPerChunkSide + bx];
                    if (air > 0)
                        pixels[offset + px] = air >= 128 ? new Color32(99, 92, 119, 255) : new Color32(67, 61, 82, 255);
                }
            }

            // One half of the undirected links. A new branch stays visible even
            // at a zoom where a narrow tunnel is thinner than a single texel.
            foreach (var site in w.ColonyTiles)
            {
                if (site.Links == 0 || site.Mx < left - 2 || site.Mx > left + width / scale + 2 ||
                    site.My < baseY - 2 || site.My > baseY + height / scale + 2) continue;
                for (int d = 0; d < 4; d++)
                {
                    var other = w.ColonyLink(site, d);
                    if (other == null) continue;
                    int x = (int)Math.Floor((site.Mx - left) * scale * stretch);
                    int y = (int)Math.Floor((site.My + .25 - baseY) * scale);
                    int dx = (int)Math.Floor((other.Mx - left) * scale * stretch) - x;
                    int dy = (int)Math.Floor((other.My + .25 - baseY) * scale) - y;
                    Color32 ink = site.Winch && other.Winch ? ExpressInk :
                        !site.Road ? new Color32(160, 132, 121, 255) :
                        site.Traffic >= 10 ? new Color32(255, 216, 124, 255) : new Color32(218, 145, 77, 255);
                    int steps = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
                    for (int j = 0; j <= steps; ++j)
                    {
                        int px = x + dx * j / steps, py = y + dy * j / steps;
                        if ((uint)px < width && (uint)py < height) pixels[py * width + px] = ink;
                    }
                }
            }
            paper.SetPixels32(pixels);
            paper.Apply(false);
        }

        private Vector2 Relative(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Plot, e.position, e.pressEventCamera ?? e.enterEventCamera, out Vector2 p);
            Rect r = Plot.rect;
            return new Vector2((p.x - r.xMin) / r.width, (p.y - r.yMin) / r.height);
        }

        internal void Zoom(double factor, Vector2 at)
        {
            if (scale <= 0) return;
            InspectingPass = null;
            tracked = null;
            double next = Math.Max(.045, Math.Min(160, scale * factor));
            cx += (at.x - .5) * width * (1 / (scale * stretch) - 1 / next);
            cy += (at.y - .5) * height * (1 / scale - 1 / next);
            stretch = 1;
            scale = next;
            autoFit = false;
            redraw = true;
        }

        public void OnScroll(PointerEventData e) => Zoom(e.scrollDelta.y > 0 ? 1.4 : 1 / 1.4, Relative(e));

        public void OnDrag(PointerEventData e)
        {
            if (scale <= 0) return;
            InspectingPass = null;
            tracked = null;
            double unit = 1.0 / (Plot.lossyScale.x * PixelsPerMeter);
            cx -= e.delta.x * unit / stretch;
            cy -= e.delta.y * unit;
            autoFit = false;
            redraw = true;
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging || e.button != PointerEventData.InputButton.Left || scale <= 0) return;
            var p = Relative(e);
            double x = X0 + p.x * width / (scale * stretch), y = Y0 + p.y * height / scale;
            if (IndexShown && p.x * Plot.rect.width < 126)
            {
                for (int i = 0; i < Math.Min(depotRows.Length, w.ColonyStationCount); ++i)
                {
                    if (Math.Abs((1 - p.y) * Plot.rect.height - DepotTop(i)) > 14) continue;
                    x = w.ColonyDepots[i].Mx;
                    y = w.ColonyDepots[i].My;
                    break;
                }
            }
            // The hub camera is locked on the player. Inspect the site on the
            // chart itself and leave the framing of the next dig untouched.
            if (w.StagePhase == StagePhase.Hub) { Focus(x, y); return; }
            // The unobscured part of the game is right of the chart.
            var camera = host.CameraCtl;
            float halfCover = 576f * camera.Cam.orthographicSize * camera.Cam.aspect / hud.LogicalSize.x;
            camera.GlideTo(x - halfCover, y);
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ColonyMarkers : MaskableGraphic
    {
        private ColonyChart plot;
        private IGameUiHost host;
        private double ox, oy, ppm, ppmX;

        internal void Init(ColonyChart chart, IGameUiHost h) { plot = chart; host = h; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (plot == null || plot.PixelsPerMeter <= 0) return;
            Rect r = rectTransform.rect;
            ppm = plot.PixelsPerMeter;
            ppmX = plot.PixelsPerMeterX;
            ox = r.xMin - plot.X0 * ppmX;
            oy = r.yMin - plot.Y0 * ppm;
            GameWorld world = host.World;
            var camera = host.CameraCtl;
            float h = camera.Cam.orthographicSize * (float)ppm;
            float w = (float)(camera.Cam.orthographicSize * ppmX) * camera.Cam.aspect;
            float left = X(camera.FocusX) - w, bottom = Y(camera.FocusY) - h;
            var edge = Theme.Seen(Theme.Bone, .42f);
            Box(vh, left, bottom, 2 * w, 1, edge);
            Box(vh, left, bottom + 2 * h, 2 * w, 1, edge);
            Box(vh, left, bottom, 1, 2 * h, edge);
            Box(vh, left + 2 * w, bottom, 1, 2 * h, edge);
            if (plot.IndexShown) Box(vh, r.xMin, r.yMin, 126, r.height, Theme.Ink900Solid);
            int index = 0;
            foreach (var depot in world.ColonyDepots)
            {
                float x = X(depot.Mx), y = Y(depot.My + .35);
                float width = depot.Deliveries < 5 ? 3 : depot.Deliveries < 25 ? 5 : 7;
                if (plot.IndexShown && index < world.FinalStageNumber)
                {
                    float labelY = r.yMax - plot.DepotTop(index++);
                    float labelX = r.xMin + 116;
                    Box(vh, labelX - 2, labelY - 2, 4, 4, Theme.ModeArea);
                    Vector2 a = new Vector2(labelX, labelY);
                    Vector2 b = new Vector2(x, y);
                    Vector2 d = (b - a).normalized;
                    var normal = new Vector2(-d.y, d.x);
                    var color = (Color32)Theme.Seen(Theme.ModeArea, .45f);
                    int start = vh.currentVertCount;
                    vh.AddVert(a, color, Vector2.zero);
                    vh.AddVert(a + normal, color, Vector2.zero);
                    vh.AddVert(b + normal, color, Vector2.zero);
                    vh.AddVert(b, color, Vector2.zero);
                    vh.AddTriangle(start, start + 1, start + 2);
                    vh.AddTriangle(start, start + 2, start + 3);
                }
                Box(vh, x - width - 1, y - 4, 2 * width + 2, 8, Theme.HudEdge);
                Box(vh, x - width, y - 3, width * 2, 6, Theme.ModeArea);
            }
            if (plot.InspectingPass != null) DrawPass(vh, plot.InspectingPass.Feet);
            foreach (WorkerAgent a in world.Crew.Workers)
            {
                if (a.StageHidden) continue;
                float x = X(a.Motor.X), y = Y(a.Motor.Y + .5);
                if (!r.Contains(new Vector2(x, y))) continue;
                Box(vh, x - 3, y - 3, 6, 6, Theme.HudEdge);
                Box(vh, x - 2, y - 2, 4, 4, a.IsPorter ? Theme.Info : Theme.Bone);
                if (!a.Backpack.IsEmpty)
                {
                    bool fast = world.ContinuousMining && world.IsExpress(a);
                    Box(vh, x - 2, y + 2, 4, 3, fast ? (Color)ColonyChart.ExpressInk : Theme.Amber);
                    if (fast) Box(vh, x - 4, y + 6, 8, 2, ColonyChart.ExpressInk);
                }
            }
            if (world.ContinuousMining && (world.RelayActive || plot.ShowingDelivery))
                DrawSled(vh, r, world);
            if (plot.StrikePoint(out float sx, out float sy) && ppm > 14)
            {
                sx += r.xMin;
                sy += r.yMin;
                for (int i = -1; i <= 1; i += 2)
                {
                    Box(vh, sx + i * 11 - 3, sy - 1, 6, 2, Theme.Amber);
                    Box(vh, sx - 1, sy + i * 11 - 3, 2, 6, Theme.Amber);
                }
            }
            float mx = X(world.Player.Motor.X), my = Y(world.Player.Motor.Y + .5);
            Box(vh, mx - 7, my - 4, 14, 8, Theme.HudEdge);
            Box(vh, mx - 4, my - 7, 8, 14, Theme.HudEdge);
            Box(vh, mx - 5, my - 2, 10, 4, Theme.Positive);
            Box(vh, mx - 2, my - 5, 4, 10, Theme.Positive);
        }

        private float X(double x) => (float)Math.Round(ox + x * ppmX);
        private float Y(double y) => (float)Math.Round(oy + y * ppm);

        private void DrawSled(VertexHelper vh, Rect r, GameWorld world)
        {
            // Stay at the true location. Don't pin an off-screen delivery to
            // an edge, cover the depot index, or move either camera.
            float left = r.xMin + (plot.IndexShown ? 126 : 0);
            if (plot.ShowingDelivery && world.StageSalePoint is Facility post && post.id == world.StagePostId)
            {
                float px = X(post.x), py = Y(post.y + .35);
                if (px - 12 > left && r.Contains(new Vector2(px, py)))
                {
                    Box(vh, px - 12, py - 5, 3, 10, ColonyChart.ExpressInk);
                    Box(vh, px + 9, py - 5, 3, 10, ColonyChart.ExpressInk);
                }
            }
            if (!world.RelayActive) return;
            float x = X(world.RelayX), y = Y(world.RelayY + .35);
            if (x - 10 < left || !r.Contains(new Vector2(x, y))) return;
            Box(vh, x - 8, y - 6, 16, 13, Theme.HudEdge);
            Box(vh, x - 6, y - 3, 12, 8, Theme.Amber);
            Box(vh, x - 2, y - 3, 4, 8, Theme.HudEdge);
            Box(vh, x - 1, y - 3, 2, 8, ColonyChart.ExpressInk);
            Box(vh, x - 10, y - 8, 20, 4, Theme.HudEdge);
            Box(vh, x - 8, y - 7, 16, 2, ColonyChart.ExpressInk);
        }

        private void DrawPass(VertexHelper vh, int[] feet)
        {
            // Pixel steps follow the actual recorded route. The pale head
            // and hollow tail distinguish the travel direction without motion.
            float x = X(feet[0] * .01), y = Y(feet[1] * .01 + .10);
            float px = x, py = y;
            for (int i = 2; i < feet.Length; i += 2)
            {
                float nx = X(feet[i] * .01), ny = Y(feet[i+1] * .01 + .10);
                float dx = nx-x, dy = ny-y;
                int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) / 2));
                for (int k=0; k<n; k++)
                {
                    float sx = Mathf.Round(x + dx*k/n), sy = Mathf.Round(y + dy*k/n);
                    if (Mathf.Abs(sx-px) + Mathf.Abs(sy-py) < 9) continue;
                    Box(vh, sx-3, sy-3, 6, 6, Theme.HudEdge);
                    Box(vh, sx-2, sy-2, 4, 4, Theme.Positive);
                    px = sx; py = sy;
                }
                x = nx; y = ny;
            }
            float ax = X(feet[0] * .01), ay = Y(feet[1] * .01 + .10);
            Box(vh, ax-5, ay-5, 10, 10, Theme.HudEdge);
            Box(vh, ax-4, ay-4, 8, 8, Theme.Positive);
            Box(vh, ax-2, ay-2, 4, 4, Theme.HudEdge);
            Box(vh, x-6, y-6, 12, 12, Theme.HudEdge);
            Box(vh, x-4, y-4, 8, 8, Theme.Positive);
            Box(vh, x-2, y-2, 4, 4, Theme.Bone);
        }

        private static void Box(VertexHelper v, float x, float y, float w, float h, Color32 color)
        {
            int i = v.currentVertCount;
            v.AddVert(new Vector3(x, y), color, Vector2.zero);
            v.AddVert(new Vector3(x, y + h), color, Vector2.zero);
            v.AddVert(new Vector3(x + w, y + h), color, Vector2.zero);
            v.AddVert(new Vector3(x + w, y), color, Vector2.zero);
            v.AddTriangle(i, i + 1, i + 2);
            v.AddTriangle(i, i + 2, i + 3);
        }
    }
}
