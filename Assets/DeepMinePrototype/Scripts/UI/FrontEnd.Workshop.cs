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
            var shade = UiKit.Flat("Quiet room",workshopRoot,new Color32(19,12,28,198));
            shade.raycastTarget = true;
            UiKit.Stretch(shade.rectTransform,0,0,0,0);
            var header = StageHeader(workshopRoot,ColonyText("광산 공방","Mine workshop","鉱山工房"),out workshopMoney);
            var close = UiKit.IconButton(header,UiKit.Ic("close"),48,ButtonKind.Secondary,() => StageBack());
            close.Rt.name = "Close workshop";
            UiKit.Place(close.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-24,-11),new Vector2(48,48));
            MineArt.ShiftButton(close);
            close.Tip(loc.T("tip.close"),"Esc");

            var frame = UiKit.Rect("Workbench",workshopRoot);
            UiKit.Center(frame,0,-44,1168,678);
            MineArt.ShiftPlate(frame,true);
            for(int i=0;i<4;i++) MineArt.Rivet(frame,12+i%2*1138,12+i/2*648);
            BuildGearBench(frame);
            var dispatch = FieldFrame(frame,"Dispatch desk",30,542,1102,104);
            shopShift = FieldText(dispatch,"",22,10,540,42,Theme.F18,Theme.Bone);
            shopNote = FieldText(dispatch,"",22,52,540,38,Theme.F15,Theme.Mid);
            sendCrew = UiKit.Button(dispatch,UiKit.Ic("crew"),ColonyText("인부만 출근","Send crew only","作業員のみ派遣"),
                Theme.F24,ButtonKind.Light,SendCrewToWork);
            sendCrew.Rt.name = "Dispatch crew";
            UiKit.TopLeft(sendCrew.Rt,588,18,492,68);
            MineArt.ShiftButton(sendCrew);
            watchCrew = UiKit.Button(dispatch,UiKit.Ic("map"),WatchFieldText(),
                Theme.F18,ButtonKind.Secondary,() => WatchHaul(benchWorkerId));
            watchCrew.Rt.name = "Watch crew";
            UiKit.TopLeft(watchCrew.Rt,588,18,222,68);
            MineArt.ShiftButton(watchCrew);
            joinCrew = UiKit.Button(dispatch,UiKit.Ic("pickaxe"),JoinFieldText(),
                Theme.F18,ButtonKind.Light,JoinFromWorkshop);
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
            if (stageBusy || w.ReturningToPost) return;
            if (w.ContinuousMining && w.StagePhase == StagePhase.Hub)
            {
                CloseWorkshop();
                StartDig();
                return;
            }
            host.JoinDispatch();
        }

        private void WatchHaul(int selected = -1)
        {
            if (stageBusy || host.MenuOpen || SystemOpen || ConfirmOpen || w.ReturningToPost ||
                !w.DispatchOnly || (StagePageOpen && !WorkshopOpen)) return;
            if (w.ContinuousMining && w.StagePhase == StagePhase.Hub)
            {
                if (!w.StartDispatch()) return;
                stageSeen = w.StagePhase;
                HideHub();
            }
            CloseWorkshop();
            var camera = host.CameraCtl;
            WorkerAgent target = selected >= 0 ? w.Crew.Get(selected) : null;
            // Visible is the renderer's culling bit. An off-camera driver is
            // exactly who we want to find after opening the workshop.
            if (target == null || target.StageOut || target.StageHidden || target.Dismissing || target.Dismissed)
            {
                target = null;
                double nearest = double.MaxValue;
                foreach (var worker in w.Crew.Workers)
                {
                    if (worker.StageOut || worker.StageHidden || worker.Dismissing || worker.Dismissed) continue;
                    // Find the active face when entering from the office,
                    // not the last position of the hidden player.
                    double dx = worker.Motor.X - (w.ContinuousMining ? w.StageDeepCellX * WorldConstants.CellSize : camera.FocusX);
                    double dy = worker.Motor.Y - (w.ContinuousMining ? w.StageDeepCellY * WorldConstants.CellSize : camera.FocusY);
                    double distance = dx * dx + dy * dy;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    target = worker;
                }
            }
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

        private void RefreshDispatch(bool working,bool available)
        {
            sendCrew.Rt.gameObject.SetActive(!working);
            sendCrew.SetInteractable(available && w.StagePhase==StagePhase.Hub);
            watchCrew.Rt.gameObject.SetActive(working);
            joinCrew.Rt.gameObject.SetActive(working);
            joinCrew.SetInteractable(working && !w.ReturningToPost);
            if (w.ContinuousMining)
            {
                watchCrew.SetInteractable(w.Crew.ActiveCount > w.RecoveringCrew && !w.ReturningToPost);
                shopShift.text = UiFmt.Length(w.StageDeepMeters) + "    ·    " + CrewActivity(out _, out _);
                shopShift.color = Theme.Positive;
                shopNote.text = w.BulkTargetTonnes > 0 ? BulkProgress() :
                    ColonyText("공방에서도 채굴과 운반은 계속돼요.",
                        "Your crew keeps working while you upgrade.",
                        "工房にいても採掘と運搬は続きます。");
                shopNote.color = Theme.Mid;
                return;
            }
            string here = loc.F("stage.title",w.StageNumber)+"    ·    "+CrewCountText();
            shopShift.text = working ? ColonyText("파견 중","On shift","派遣中")+"   ·   "+here+
                "    +"+UiFmt.Money(w.StageEarnedCents)
                : sawDispatch ? ColonyText("파견 완료","Crew returned","派遣完了")+"   ·   "+here : here;
            if(w.BulkTargetTonnes>0) shopShift.text+="\n"+BulkProgress();
            shopShift.color = working ? Theme.Positive : Theme.Bone;
            bool onlyDrivers = available;
            foreach (var worker in w.Crew.Workers)
            {
                if (!AvailableForGear(worker) || worker.EquippedGear==StaffGear.Cart) continue;
                onlyDrivers = false;
                break;
            }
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
