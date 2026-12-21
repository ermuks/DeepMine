using UnityEngine;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private RectTransform workTools;
        private UiKit.UiButton joinField, followWorker;
        private bool showingFollowStop;
        private float emptyViewTime;

        private void BuildWorkTools()
        {
            workTools = UiKit.Rect("Field workshop", layer);
            UiKit.Place(workTools,Vector2.one,Vector2.one,Vector2.one,new Vector2(-Theme.Edge,-150),new Vector2(196,194));
            // Keep the current mode and the action that leaves it together, even when
            // haul notifications or a worker's name replace the orders caption.
            var watch = UiKit.Rect("Watching crew", workTools);
            UiKit.TopLeft(watch, 0, 0, 196, 142);
            MineArt.ShiftPlate(watch).raycastTarget = true;
            var eye = UiKit.Icon(watch, UiKit.Ic("observe"), 28, Color.white);
            UiKit.TopLeft(eye.rectTransform, 16, 8, 28, 28);
            eye.raycastTarget = false;
            FieldText(watch, ColonyText("관전 중", "Watching", "観戦中"), 46, 2, 132, 40,
                Theme.F18, OfficeDetails.FocusInk, TextAnchor.MiddleCenter);
            UiKit.UiButton AddKey(string name, string caption, string icon, ButtonKind kind, UnityEngine.Events.UnityAction click)
            {
                var b = UiKit.Button(workTools,UiKit.Ic(icon),caption,Theme.F18,kind,click);
                b.Rt.name = name;
                MineArt.ShiftButton(b);
                return b;
            }
            joinField = AddKey("Join field",JoinFieldText(),"pickaxe",ButtonKind.Light,() => host.JoinDispatch());
            followWorker = AddKey("Follow worker", FollowWorkerText(false), "helmet", ButtonKind.Secondary, ToggleWorkerFollow);
            var bench = AddKey("Field workshop button",ColonyText("공방","Workshop","工房"),"upgrade",ButtonKind.Secondary,OpenWorkshop);
            UiKit.TopLeft(joinField.Rt,0,44,196,46);
            UiKit.TopLeft(followWorker.Rt,0,96,196,46);
            UiKit.TopLeft(bench.Rt,0,148,196,46);
        }

        private string FollowWorkerText(bool tracking) => tracking
            ? ColonyText("따라가기 해제", "Stop following", "追跡を解除")
            : ColonyText("인부 따라가기", "Follow worker", "作業員を追う");

        private void ToggleWorkerFollow()
        {
            if (!w.DispatchOnly || w.StagePhase != StagePhase.Running || w.ReturningToPost || stageBusy ||
                StagePageOpen || ColonyMapOpen || host.MenuOpen || SystemOpen || ConfirmOpen) return;
            var camera = host.CameraCtl;
            if (camera.ObservedWorker != null) camera.Unfollow();
            else if (FindWatchTarget() is WorkerAgent worker) camera.ObserveWorker(worker);
        }

        private void RefreshWatchActions(float dt)
        {
            bool tracking = host.CameraCtl.ObservedWorker != null;
            if (tracking != showingFollowStop)
            {
                showingFollowStop = tracking;
                followWorker.SetText(FollowWorkerText(tracking));
                followWorker.SetIcon(UiKit.Ic(tracking ? "fit" : "helmet"));
            }
            bool available = false, inView = false;
            foreach (var worker in w.Crew.Workers)
            {
                if (!CanWatchWorker(worker)) continue;
                available = true;
                if (worker.Visible) { inView = true; break; }
            }
            followWorker.SetInteractable(available);
            // Brief gaps between workers shouldn't swap emphasis. Never move
            // the camera here, even when the player pans into an empty tunnel.
            emptyViewTime = available && !tracking && !inView ? emptyViewTime + dt : 0f;
            bool install = w.OilFieldReached && !w.OilPipeInstalled;
            bool lost = !install && emptyViewTime >= .75f;
            followWorker.SetKind(lost ? ButtonKind.Light : ButtonKind.Secondary);
            joinField.SetKind(install || lost ? ButtonKind.Secondary : ButtonKind.Light);
        }

        private void TickDispatch(bool visible, float dt)
        {
            bool show = visible && w.DispatchOnly && !w.ReturningToPost && !StagePageOpen && !ColonyMapOpen && !stageBusy;
            if (show && workTools == null) BuildWorkTools();
            if (show) RefreshWatchActions(dt);
            else emptyViewTime = 0f;
            if (workTools != null && workTools.gameObject.activeSelf != show) workTools.gameObject.SetActive(show);
        }
    }
}
