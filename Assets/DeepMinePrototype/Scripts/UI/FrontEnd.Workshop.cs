using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // Sibling of the office and the field, not a new simulation. The same
        // bench stays open across departure, deliveries and the last return.
        private RectTransform workshopRoot, workshopLauncher;
        private Text workshopMoney, shopShift, shopNote;

        private string BulkProgress()
        {
            string volume=UiFmt.Mass(w.BulkSoldGrams)+" / "+w.BulkTargetTonnes+" t";
            return ColonyText("인부 납품  ","Crew deliveries  ","仲間の納品  ")+volume+
                (w.BulkPremium>0 ? "   ·   +"+UiFmt.Money(w.BulkPremium) :
                    ColonyText("   ·   초과분 보너스","   ·   Bonus above target","   ·   超過ボーナス"));
        }
        private UiKit.UiButton sendCrew, joinCrew, watchCrew;
        private float workshopPoll, workshopAge;
        private CanvasGroup workshopGroup;
        private bool sawDispatch;
        public bool WorkshopOpen => workshopRoot != null && workshopRoot.gameObject.activeSelf;

        // The first recruit already has a direct link in their profile.
        private bool ShowWorkshopLauncher
        {
            get
            {
                if (w.Crew.ActiveCount < 1) return false;
                if (w.ContinuousMining) return true;
                if (w.StageNumber >= 3 || (w.Crew.ActiveCount >= 2 && (w.StageNumber >= 2 || w.CrewSales > 0))) return true;
                foreach (var a in w.Crew.Workers)
                    if (AvailableForGear(a) && (w.GearLevel(a,StaffGear.Pick) > 0 ||
                        w.GearLevel(a,StaffGear.Survey) > 0 || w.GearLevel(a,StaffGear.Cart) > 0)) return true;
                return false;
            }
        }

        private void BuildWorkshopLauncher()
        {
            var entry = UiKit.Blank(officeControls, ButtonKind.Secondary, OpenWorkshop);
            workshopLauncher = entry.Rt;
            entry.Rt.name = "Open workshop";
            UiKit.TopLeft(entry.Rt, Theme.Edge, 106, 248, 62);
            MineArt.ShiftButton(entry);
            var workshopBadge = UiKit.Icon(entry.Rt, UiKit.Ic("upgrade"), 44, Color.white);
            UiKit.TopLeft(workshopBadge.rectTransform, 24, 8, 44, 44);
            entry.Label = FieldText(entry.Rt, w.ContinuousMining ? ColonyText("광산 공방","Workshop","鉱山工房") :
                ColonyText("공방 · 파견","Workshop","工房・派遣"),
                84, 4, 154, 50, Theme.F18, Color.white, TextAnchor.MiddleCenter);
            entry.Apply();
            entry.Rt.gameObject.SetActive(ShowWorkshopLauncher);
        }

        public void OpenWorkshop()
        {
            if (stageBusy || StagePageOpen || host.MenuOpen || SystemOpen || ConfirmOpen ||
                hud.Panels.Open != PanelId.None || (!StageHubOpen && !w.DispatchOnly)) return;
            CloseColonyMap();
            if (workshopRoot == null) BuildWorkshop();
            workshopRoot.gameObject.SetActive(true);
            workshopRoot.SetAsLastSibling();
            workshopAge = 0;
            workshopGroup.alpha = DeviceSettings.ReduceMotion ? 1 : 0;
            sawDispatch = w.DispatchOnly;
            SelectBench();
            MineAudio.Cue("open");
        }

        public void CloseWorkshop()
        {
            if (!WorkshopOpen) return;
            workshopRoot.gameObject.SetActive(false);
        }

        private void BuildWorkshop()
        {
            workshopRoot = UiKit.Rect("Cart workshop",layer);
            UiKit.Stretch(workshopRoot,0,0,0,0);
            UiKit.OwnCanvas(workshopRoot,true);
            workshopGroup = workshopRoot.gameObject.AddComponent<CanvasGroup>();
            var room = UiKit.Rect("Workshop interior",workshopRoot).gameObject.AddComponent<RawImage>();
            room.texture = MineArt.Office();
            room.raycastTarget = false;
            var fit = room.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = (float)room.texture.width / room.texture.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            var shade = UiKit.WindowShade("Quiet room", workshopRoot);
            var header = StageHeader(workshopRoot,ColonyText("광산 공방","Mine workshop","鉱山工房"),out workshopMoney);
            var close = WindowClose(header, shade, 48, () => StageBack(), "Esc");
            close.Rt.name = "Close workshop";
            UiKit.Place(close.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-24,-11),new Vector2(48,48));
            MineArt.ShiftButton(close);

            var frame = UiKit.Rect("Workbench",workshopRoot);
            UiKit.Center(frame,0,-44,1168,678);
            MineArt.WindowPlate(frame).raycastTarget = true;
            for(int i=0;i<4;i++) MineArt.Rivet(frame,12+i%2*1138,12+i/2*648);
            BuildGearBench(frame);
            var dispatch = FieldFrame(frame,"Dispatch desk",30,542,1102,104);
            shopShift = FieldText(dispatch,"",22,10,540,42,Theme.F18,Theme.Bone);
            shopShift.supportRichText = false;
            shopNote = FieldText(dispatch,"",22,52,540,38,Theme.F15,Theme.Mid);
            // Keep long custom names and translated delivery counts inside the desk.
            shopShift.horizontalOverflow = shopNote.horizontalOverflow = HorizontalWrapMode.Wrap;
            shopShift.verticalOverflow = shopNote.verticalOverflow = VerticalWrapMode.Truncate;
            sendCrew = UiKit.Button(dispatch,UiKit.Ic("crew"),ColonyText("인부만 출근","Send crew only","作業員のみ派遣"),
                Theme.F24,ButtonKind.Light,SendCrewToWork);
            sendCrew.Rt.name = "Dispatch crew";
            UiKit.TopLeft(sendCrew.Rt,588,18,492,68);
            MineArt.ShiftButton(sendCrew);
            watchCrew = UiKit.Button(dispatch,UiKit.Ic("observe"),WatchFieldText(),
                Theme.F18,ButtonKind.Secondary,() => WatchHaul(personalBench.gameObject.activeSelf ? benchWorkerId : -1));
            watchCrew.Rt.name = "Watch crew";
            UiKit.TopLeft(watchCrew.Rt,588,18,222,68);
            MineArt.ShiftButton(watchCrew);
            joinCrew = UiKit.Button(dispatch,UiKit.Ic("pickaxe"),JoinFieldText(),
                Theme.F18,ButtonKind.Secondary,JoinFromWorkshop);
            joinCrew.Rt.name = "Join crew";
            UiKit.TopLeft(joinCrew.Rt,822,18,258,68);
            MineArt.ShiftButton(joinCrew);
        }

        private void SendCrewToWork()
        {
            if (w.ContinuousMining || stageBusy || w.DispatchOnly || !w.StartDispatch()) return;
            sawDispatch = true;
            if (host.IsPaused) host.TogglePause();
            SaveWorkshop();
            RefreshWorkshop();
        }

        private void SaveWorkshop()
        {
            if (host is GameBootstrap game) game.SaveGame(true);
            else host.SaveGame();
        }

        private void JoinFromWorkshop()
        {
            if (stageBusy || w.ShiftPending || w.ReturningToPost) return;
            if (w.ContinuousMining && w.StagePhase == StagePhase.Hub)
            {
                CloseWorkshop();
                StartDig();
                return;
            }
            host.JoinDispatch();
        }

        private static bool CanWatchWorker(WorkerAgent a) =>
            AvailableForGear(a) && !a.StageOut && !a.StageHidden;

        // Both entering the mine and finding the crew again target the working
        // face, including workers outside the current camera's culling bounds.
        private WorkerAgent FindWatchTarget()
        {
            var camera = host.CameraCtl;
            double x = w.ContinuousMining ? w.StageDeepCellX * WorldConstants.CellSize : camera.FocusX;
            double y = w.ContinuousMining ? w.StageDeepCellY * WorldConstants.CellSize : camera.FocusY;
            WorkerAgent target = null;
            double nearest = double.MaxValue;
            foreach (var worker in w.Crew.Workers)
            {
                if (!CanWatchWorker(worker)) continue;
                double dx = worker.Motor.X - x, dy = worker.Motor.Y - y;
                double distance = dx * dx + dy * dy;
                if (distance >= nearest) continue;
                nearest = distance;
                target = worker;
            }
            return target;
        }

        private void WatchHaul(int selected = -1)
        {
            if (stageBusy || w.ShiftPending || host.MenuOpen || SystemOpen || ConfirmOpen || w.ReturningToPost ||
                !w.DispatchOnly || (StagePageOpen && !WorkshopOpen)) return;
            if (w.ContinuousMining && w.StagePhase == StagePhase.Hub)
            {
                if (!w.StartDispatch()) return;
                if (w.TimedShifts && host.IsPaused) host.TogglePause();
                stageSeen = w.StagePhase;
                HideHub();
            }
            CloseWorkshop();
            var camera = host.CameraCtl;
            WorkerAgent target = selected >= 0 ? w.Crew.Get(selected) : null;
            // Visible is the renderer's culling bit. An off-camera driver is
            // exactly who we want to find after opening the workshop.
            if (CanWatchWorker(target) && w.ContinuousMining)
            {
                camera.ObserveWorker(target);
                return;
            }
            if (!CanWatchWorker(target)) target = FindWatchTarget();
            if (target != null) camera.LookAt(target.Motor.X, target.Motor.Y + .6);
        }

        private void TickWorkshop(float dt)
        {
            if (host.MenuOpen || SystemOpen) return;
            if (workshopRoot.GetSiblingIndex() != layer.childCount-1)
                workshopRoot.SetAsLastSibling();
            workshopAge += dt;
            workshopGroup.alpha = DeviceSettings.ReduceMotion ? 1 : Mathf.Clamp01(workshopAge/.12f);
            TickGearBench(dt);
            if (workshopPoll<=0 || (sawDispatch && !w.DispatchOnly && joinCrew.Rt.gameObject.activeSelf))
                RefreshWorkshop();
            workshopPoll -= dt;
        }

        private void RefreshWorkshop()
        {
            workshopPoll=.2f;
            bool working = w.DispatchOnly;
            bool available = w.Crew.ActiveCount>0;
            workshopMoney.text = UiFmt.Money(w.Wallet.BalanceCents);
            RefreshGearBench();
            RefreshDispatch(working,available);
        }

        private bool HasNonDriver(WorkerAgent except = null)
        {
            foreach (var a in w.Crew.Workers)
                if (a != except && AvailableForGear(a) && a.EquippedGear != StaffGear.Cart) return true;
            return false;
        }

        private string WorkshopRecord(WorkerAgent a)
        {
            if (a.EquippedGear != StaffGear.Cart)
                return ColonyText("채굴  ","Mined  ","採掘  ") + UiFmt.Mass(a.ShiftMinedGrams) +
                    ColonyText("    ·    입고  ","    ·    Delivered  ","    ·    入庫  ") + UiFmt.Mass(a.ShiftSoldGrams);

            // A pickup is still in transit. Only paid trips belong in these counts.
            string total = UiFmt.Count(a.CartHauls);
            string shared = UiFmt.Count(a.Loadout.deliveredByCrew);
            string record = ColonyText("배송 " + total + "회   ·   동료 짐 포함 " + shared + "회",
                "Trips " + total + "   ·   With crew cargo " + shared,
                "配達 " + total + "回   ·   仲間の荷物を含む " + shared + "回");
            return a.Loadout.relayCargo ? record + ColonyText("   ·   동료 짐 적재 중",
                "   ·   Crew cargo on board","   ·   仲間の荷物を積載中") : record;
        }

        private void RefreshWorkshopCrew(bool onlyDrivers)
        {
            var a = w.Crew.Get(benchWorkerId);
            bool personal = personalBench.gameObject.activeSelf && AvailableForGear(a);
            bool watchSelected = personal && CanWatchWorker(a);
            watchCrew.SetInteractable(!w.ShiftPending && w.Crew.ActiveCount > w.RecoveringCrew && !w.ReturningToPost);
            watchCrew.SetText(watchSelected && !ReadyForShift ? ColonyText("이 인부 보기","Watch worker","この人を見る") : WatchFieldText());
            joinCrew.SetText(OfficeEntryText());
            if (personal)
            {
                string duty = a.IsPorter ? ColonyText("운반 담당","Porter","運搬係") :
                    a.EquippedGear == StaffGear.Cart ? ToolTitle(StaffGear.Cart) : GearDuty(a.EquippedGear);
                shopShift.text = duty + "   ·   " +
                    PartyActivity((int)(a.StageOut ? WorkerState.Count : a.State));
                shopShift.color = watchSelected ? Theme.Positive : Theme.Mid;
            }
            else
            {
                shopShift.text = UiFmt.Length(w.StageDeepMeters) + "    ·    " + CrewActivity(out _, out _);
                shopShift.color = Theme.Positive;
            }

            bool lastMiner = personal && benchTool == StaffGear.Cart && a.EquippedGear != StaffGear.Cart &&
                !HasNonDriver(a);
            shopNote.color = onlyDrivers || lastMiner ? Theme.Amber : Theme.Mid;
            if (onlyDrivers)
                shopNote.text = ColonyText("전원 수레 담당   ·   동료 짐을 모으려면 수레 없는 인부가 필요해요.",
                    "All drive carts. Crew pickup needs a miner without a cart.",
                    "全員が運搬担当です。集荷にはトロッコのない仲間が必要です。");
            else if (lastMiner)
                shopNote.text = ColonyText("마지막 채굴 인부예요. 수레를 맡기면 본인과 소장의 짐을 운반해요.",
                    "Last miner. This driver can haul their own ore and yours.",
                    "最後の採掘担当です。装備すると本人と所長の荷物を運びます。");
            else if (personal)
                shopNote.text = WorkshopRecord(a);
            else
                shopNote.text = w.BulkTargetTonnes > 0 ? BulkProgress() : "";
        }

        private void RefreshDispatch(bool working,bool available)
        {
            sendCrew.Rt.gameObject.SetActive(!working);
            sendCrew.SetInteractable(available && w.StagePhase==StagePhase.Hub);
            watchCrew.Rt.gameObject.SetActive(working);
            joinCrew.Rt.gameObject.SetActive(working);
            joinCrew.SetInteractable(working && !w.ReturningToPost && !w.ShiftPending);
            bool onlyDrivers = available && !HasNonDriver();
            if (w.ContinuousMining)
            {
                RefreshWorkshopCrew(onlyDrivers);
                return;
            }
            string here = loc.F("stage.title",w.StageNumber)+"    ·    "+CrewCountText();
            shopShift.text = working ? ColonyText("파견 중","On shift","派遣中")+"   ·   "+here+
                "    +"+UiFmt.Money(w.StageEarnedCents)
                : sawDispatch ? ColonyText("파견 완료","Crew returned","派遣完了")+"   ·   "+here : here;
            if(w.BulkTargetTonnes>0) shopShift.text+="\n"+BulkProgress();
            shopShift.color = working ? Theme.Positive : Theme.Bone;
            shopNote.color = onlyDrivers ? Theme.Amber : Theme.Mid;
            shopNote.text = onlyDrivers ? ColonyText("전원이 수레 담당이에요. 동료 짐을 받으려면 채굴 인부가 필요해요.",
                "All are drivers. Keep a miner to supply the carts.",
                "全員が運搬担当です。仲間から集荷するには採掘担当が必要です。") :
                working ? ColonyText("현장에서 직접 지름길을 뚫어 줄 수 있어요.",
                "Join the crew to dig a shortcut.","現場に合流して近道を掘れます。")
                : ColonyText("한 번만 출근합니다. 자동 투척은 쉬어요.",
                    "One shift only. No automatic throws.","1回のみ出勤。自動投げは休止します。");
        }
    }
}
