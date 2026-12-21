using NUnit.Framework;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class FieldFeedbackTests
    {
        [UnityTest]
        public IEnumerator OfficeKeepsMiningDuringObservationAndJoining()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            void Press(string name)
            {
                var target = GameObject.Find(name);
                Assert.IsNotNull(target, name);
                var control = target.GetComponent<Button>();
                Assert.IsTrue(control.IsInteractable(), name);
                control.onClick.Invoke();
            }
            void Capture(string name)
            {
                var folder = GameBootstrap.Arg("-dmLobbyFrames");
                if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
            }
            IEnumerator Until(System.Func<bool> condition, string label)
            {
                float end = Time.realtimeSinceStartup + 15;
                while (!condition() && Time.realtimeSinceStartup < end) yield return null;
                Assert.IsTrue(condition(), label);
                yield return null;
            }
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                bool InOffice() => front.StageHubOpen && !front.StageFading && w.StagePhase == StagePhase.Hub;
                bool InField() => !front.StageHubOpen && !front.StageFading && w.StagePhase == StagePhase.Running;
                Assert.IsTrue(w.ContinuousMining);
                yield return Until(InOffice, "Initial office");
                Assert.IsTrue(w.Player.StageHidden && w.DispatchOnly);
                Assert.IsNull(front.StageUnlockRect);
                Assert.Greater(w.Crew.Count, 0);
                var worker = w.Crew.Workers[0];
                long cuts = worker.LifetimeStrikes;
                yield return Until(() => worker.LifetimeStrikes > cuts, "The crew works inside the office");
                Assert.IsFalse(string.IsNullOrEmpty(GameObject.Find("Office crew activity").GetComponent<Text>().text));
                Capture("live-office");

                front.StageHubPress(1);
                yield return Until(InField, "The door joins the field");
                Assert.IsFalse(w.DispatchOnly || w.Player.StageHidden);
                Press("PostReturn");
                yield return Until(InOffice, "Leave the field without recalling the crew");
                Press("Observe mine");
                yield return Until(() => InField() && w.DispatchOnly, "Watch live crew");
                Assert.IsTrue(w.Player.StageHidden);
                yield return new WaitForSecondsRealtime(.3f);
                Capture("observe-crew");
                Press("Join field");
                Assert.IsFalse(w.DispatchOnly || w.Player.StageHidden);
                Press("PostReturn");
                yield return Until(InOffice, "Back from observing");

                Press("Open workshop");
                yield return Until(() => front.WorkshopOpen, "Open workbench");
                cuts = worker.LifetimeStrikes;
                yield return Until(() => worker.LifetimeStrikes > cuts, "The mine keeps running behind the bench");
                Capture("live-workshop");
                Press("Join crew");
                yield return Until(InField, "Join from workshop");
                Assert.IsFalse(front.WorkshopOpen || w.DispatchOnly || w.Player.StageHidden);
                Assert.AreSame(worker, w.Crew.Workers[0]);
                Assert.Greater(worker.LifetimeStrikes, cuts);

                // Exercise a discovery made by the crew with the office
                // already open. Neither a screen change nor a second shift
                // may be required to see and install the pipe.
                Press("PostReturn");
                yield return Until(InOffice, "Office before discovery");
                w.RestoreStage(w.FinalStageNumber, false, 800, -90000, 0);
                w.ResumeCargoRun(null);
                Assert.IsFalse(w.OilFieldReached || w.CanInstallOilPipe);
                Assert.IsNull(front.OilInstallRect);
                DebugWorldTools.Carve(w, 3, -999.9, 13, -996);
                w.Nav.NodeOfFoot(8, -999.9, out int nx, out int ny);
                worker.Motor.Teleport(w.Nav, nx, ny);
                long goal = w.StageFloorCellY;
                w.Terrain.SetCell(800, goal, w.Defs.Materials.IdOf("Soil"));
                var cut = MiningShape.Make(MiningShapeType.Square, 1, 1, 800, goal, 0, -1);
                var hit = w.Mining.Strike(cut, worker.Gate, worker.Backpack, new StrikeResult(w.Defs.Materials.Count));
                Assert.AreEqual(1, hit.Removed);
                w.OnStrikeCompleted(worker, cut, hit);
                Assert.IsTrue(w.OilFieldReached && w.CanInstallOilPipe && InOffice());
                yield return Until(() => front.OilWellRect(1) != null && front.OilInstallRect != null, "Oil well controls");
                Capture("office-well");
                front.OilWellRect(1).GetComponent<Button>().onClick.Invoke();
                front.OilInstallRect.GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(front.OilEndingOpen && w.OilPipeInstalled && w.GoalReached);
                if (!front.OilEndingFinished) front.OilReplayRect.GetComponent<Button>().onClick.Invoke();
                yield return Until(() => front.OilEndingFinished, "Oil ending");
                Capture("office-oil-ending");
                front.OilContinueRect.GetComponent<Button>().onClick.Invoke();
                yield return Until(() => InOffice() && front.OilInstallRect != null, "Return from oil ending");
                Assert.IsFalse(w.CanInstallOilPipe || w.InstallOilPipe());
            }
            finally { GameBootstrap.TestMode = previous; }
        }

        [UnityTest]
        public IEnumerator WorkshopTracksItsWorkerAndOnlyJoiningShowsThePlayerLantern()
        {
            bool previous=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;++i) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                if(host.IsPaused) host.TogglePause();
                var w=host.World;
                var front=host.Hud.Front;
                yield return new WaitForSecondsRealtime(1.5f);
                Assert.IsTrue(front.StageHubOpen && w.ContinuousMining);
                var worker=w.Crew.Workers[0];
                w.Wallet.Earn(1_000_000);
                var pack=PlayerTraining.Nodes(PlayerPage.Backpack);
                Assert.IsTrue(w.BuyTraining(pack[0]));
                Assert.IsTrue(w.BuyTraining(pack[1]));
                void Click(string name)
                {
                    var target=GameObject.Find(name);
                    Assert.IsNotNull(target,name);
                    var button=target.GetComponent<Button>();
                    Assert.IsTrue(button.IsInteractable(),name);
                    button.onClick.Invoke();
                }
                Click("Open workshop");
                yield return new WaitForSecondsRealtime(.45f);
                Click("Watch crew");
                yield return new WaitForSecondsRealtime(.65f);
                Assert.IsTrue(w.DispatchOnly && w.Player.StageHidden && !front.WorkshopOpen);
                Assert.AreSame(worker,host.CameraCtl.ObservedWorker);
                Assert.IsNull(GameObject.Find("Lantern range"));
                Click("Join field");
                yield return new WaitForSecondsRealtime(.65f);
                Assert.IsFalse(w.DispatchOnly || w.Player.StageHidden);
                Assert.IsNull(host.CameraCtl.ObservedWorker);
                var label=GameObject.Find("Lantern range");
                Assert.IsNotNull(label);
                var range=(w.FindRange*WorldConstants.CellSize).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
                Assert.AreEqual("탐사등  "+range+UiFmt.Nb+"m",label.GetComponent<Text>().text);
                var folder=GameBootstrap.Arg("-dmLobbyFrames");
                if(!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,"joined-lantern.png"));
            }
            finally { GameBootstrap.TestMode=previous; }
        }

        [UnityTest]
        public IEnumerator CrewSignCanBePlacedAndRecovered()
        {
            bool previous=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            void Press(string name)
            {
                var target=GameObject.Find(name);
                Assert.IsNotNull(target,name);
                var control=target.GetComponent<Button>();
                Assert.IsTrue(control.IsInteractable(),name);
                control.onClick.Invoke();
            }
            void Capture(string name)
            {
                var folder=GameBootstrap.Arg("-dmLobbyFrames");
                if(!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,name+".png"));
            }
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if(host.IsPaused) host.TogglePause();
                var w=host.World;
                var front=host.Hud.Front;
                w.RestoreStage(6,false,540,-10000,0);
                w.Wallet.Earn(w.SignCostCents);
                yield return new WaitForSecondsRealtime(1.5f);
                front.StageHubPress(0);
                yield return new WaitForSecondsRealtime(.65f);
                front.ManagementRect.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(.6f);
                Capture("sign-shop");
                var wallet=w.Wallet.BalanceCents;
                Press("Buy crew sign");
                Assert.IsTrue(w.SignOwned);
                Assert.AreEqual(wallet-w.SignCostCents,w.Wallet.BalanceCents);
                for(int i=0;i<4 && front.SkillWebOpen;i++) { front.StageBack(); yield return null; }
                w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                host.TogglePause();
                DebugWorldTools.Carve(w,6,-2.5,10,-.3);
                host.CameraCtl.ZoomIndex=3;
                host.CameraCtl.LookAt(8,-1.25);
                yield return new WaitForSecondsRealtime(.75f);
                Press("Crew sign");
                Assert.IsTrue(front.PlacingCrewSign);
                host.RightClickAt(8,-1.25);
                Assert.IsFalse(front.PlacingCrewSign);
                Press("Crew sign");
                Assert.IsTrue(front.StageBack());
                Assert.IsFalse(front.PlacingCrewSign);
                Press("Crew sign");
                long strikes=w.Player.LifetimeStrikes;
                host.ClickAt(new WorldPoint(8,.25));
                Assert.IsTrue(front.PlacingCrewSign);
                Assert.IsFalse(w.SignPlaced);
                host.ClickAt(new WorldPoint(8.005,-1.245));
                Assert.IsTrue(w.SignPlaced);
                Assert.IsFalse(front.PlacingCrewSign);
                Assert.AreEqual(strikes,w.Player.LifetimeStrikes);
                Assert.Zero(w.Player.PendingCount);
                yield return new WaitForSecondsRealtime(.25f);
                var boundary=GameObject.Find("Crew sign perimeter");
                Assert.IsNotNull(boundary);
                var renderer=boundary.GetComponent<CanvasRenderer>();
                Assert.IsNotNull(renderer);
                Assert.IsFalse(renderer.cull);
                Assert.Greater(renderer.GetMesh().vertexCount,150,"Expected visible post and exclusion perimeter");
                Assert.IsFalse(boundary.GetComponent<Graphic>().raycastTarget);
                Capture("sign-placed");
                Press("Crew sign");
                Assert.IsFalse(w.SignPlaced);
                Press("Crew sign");
                host.ClickAt(new WorldPoint(8.405,-1.245));
                Assert.IsTrue(w.SignPlaced);
                Assert.AreEqual(wallet-w.SignCostCents,w.Wallet.BalanceCents);
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode=previous; }
        }

        [UnityTest]
        public IEnumerator SupplySledUsesTheRecordedRouteWithoutMovingTheCamera()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                var folder = GameBootstrap.Arg("-dmLobbyFrames");
                void Capture(string key)
                {
                    if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, key + ".png"));
                }
                void Fits(Text label) => Assert.LessOrEqual(label.preferredWidth, label.rectTransform.rect.width + 1, label.text);

                // An isolated save fixture with both real posts. Replay a sled
                // halfway through its 100 m journey, then advance only traffic.
                DebugWorldTools.Carve(w, 6.5, -700.5, 9.5, -598.5);
                var src = w.Facilities.Add(FacilityKind.Outpost, 8, -600, 1, 0, 0);
                var dst = w.Facilities.Add(FacilityKind.Outpost, 8, -700, 1, 0, 0);
                w.RestoreStage(12, false, 800, -70000, dst.id);
                w.ResumeCargoRun(null);
                w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                host.TogglePause();
                Assert.AreEqual(700d, w.StageBaseDepth);
                w.Nav.NodeOfFoot(src.x, src.y, out int x, out int y);
                w.Nav.NodeOfFoot(dst.x, dst.y, out _, out int bottom);
                int steps = y - bottom;
                var nodes = new int[2 * (steps + 1)];
                for (int i = 0; i <= steps; ++i)
                {
                    nodes[2 * i] = x;
                    nodes[2 * i + 1] = y - i;
                }
                int mid = steps / 2;
                var gate = new RelayGate { x = x, y = y - mid + 1, u = x, v = y - mid - 1 };
                w.RestoreColony(new ColonySave
                {
                    expressTrips = 1, expressDeliveries = 1,
                    depots = new[] { 800, -60000, 1 },
                    relay = new RelaySave
                    {
                        from = 600, to = 700, source = src.id, destination = dst.id, stock = 1,
                        gates = new[] { gate }, gateStart = (mid - 1) * 2, gateEnd = (mid + 1) * 2,
                        route = nodes, index = 2 * mid
                    }
                });
                Assert.IsTrue(w.RelayActive);
                Assert.AreEqual(.5d, w.RelayProgress, .001);
                host.CameraCtl.ZoomIndex = 3;
                host.CameraCtl.LookAt(8, -649.8);
                yield return new WaitForSecondsRealtime(.45f);
                var subtitle = front.ColonyButtonRect.Find("Loaded shortcut trips").GetComponent<Text>();
                StringAssert.Contains("썰매", subtitle.text);
                StringAssert.Contains("50%", subtitle.text);
                Fits(subtitle);
                Assert.IsFalse(front.ColonyMapOpen);
                double focusX = host.CameraCtl.FocusX, focusY = host.CameraCtl.FocusY;
                Capture("relay-field");
                front.ToggleColonyMap();
                yield return new WaitForSecondsRealtime(.35f);
                var route = front.ColonyChartRect.parent.Find("Haul route").GetComponent<Text>();
                var status = front.ColonyChartRect.parent.Find("Haul status").GetComponent<Text>();
                StringAssert.Contains("600", route.text);
                StringAssert.Contains("700", route.text);
                StringAssert.Contains("50%", status.text);
                Fits(route);
                Fits(status);
                Capture("relay-route");
                w.TickColony(1f);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.Less(w.RelayY, -650);
                Assert.AreNotEqual(.5d, w.RelayProgress);
                StringAssert.DoesNotContain("50%", status.text);
                Assert.Zero(w.ExpressDigPercent);
                for (int i = 0; i < 1200 && w.RelayActive; ++i) w.TickColony(1f / 60);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.AreEqual(1, w.RelayLoads);
                Assert.AreEqual(50, w.ExpressDigPercent);
                StringAssert.Contains("도착", status.text);
                StringAssert.Contains("+50%", subtitle.text);
                Fits(status);
                Assert.AreEqual(focusX, host.CameraCtl.FocusX, .01);
                Assert.AreEqual(focusY, host.CameraCtl.FocusY, .01);
                Assert.IsTrue(host.IsPaused);
                Capture("relay-delivered");
                front.CloseColonyMap();
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = previous; }
        }

        [UnityTest]
        public IEnumerator ShortcutMiningBoostBelongsToThisLayer()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                w.RestoreStage(8, false, 800, -30000, 0);
                w.ResumeCargoRun(null);
                w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                host.TogglePause();
                Assert.AreEqual(300d, w.StageBaseDepth);
                var tab = front.ColonyButtonRect;
                var subtitle = tab.Find("Loaded shortcut trips").GetComponent<Text>();
                // Keep trip totals constant. The layer and its credited
                // deliveries alone must refresh the displayed benefit.
                var shipment = new ColonySave { expressTrips = 8, expressDeliveries = 6, expressLayer = 8 };
                foreach (int loads in new[] { 0, 1, 2, 3 })
                {
                    shipment.expressLoads = loads;
                    w.RestoreColony(shipment);
                    yield return new WaitForSecondsRealtime(.35f);
                    Assert.LessOrEqual(subtitle.preferredWidth, subtitle.rectTransform.rect.width + 1, subtitle.text);
                    if (loads == 0)
                    {
                        StringAssert.Contains("지름길", subtitle.text);
                        StringAssert.DoesNotContain("%", subtitle.text);
                        continue;
                    }
                    string gain = "+" + (25 * (loads + 1)) + "%";
                    StringAssert.Contains(gain, subtitle.text);
                    var tip = tab.GetComponent<UiTip>();
                    Assert.IsTrue(tip.enabled);
                    StringAssert.Contains("현재 지층", tip.Status);
                    StringAssert.Contains(gain, tip.Status);
                }
                string folder = GameBootstrap.Arg("-dmLobbyFrames");
                if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, "shortcut-layer.png"));
                shipment.expressLayer = 7;
                w.RestoreColony(shipment);
                yield return new WaitForSecondsRealtime(.35f);
                StringAssert.Contains("지름길", subtitle.text);
                StringAssert.DoesNotContain("%", subtitle.text);
                var help = tab.GetComponent<UiTip>();
                Assert.IsTrue(help.enabled);
                Assert.IsTrue(string.IsNullOrEmpty(help.Status));
                StringAssert.Contains("납품", help.Desc);
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = previous; }
        }

        [UnityTest]
        public IEnumerator LoadedShortcutUpdatesMapWithoutTakingFocus()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                Assert.IsTrue(w.ContinuousMining);
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                host.TogglePause();

                DebugWorldTools.Carve(w, 4, -2.5, 5.9, -1.7);
                DebugWorldTools.Carve(w, 6.1, -2.5, 8, -1.7);
                var a = DebugWorldTools.SpawnWorker(w, 5, -2.5);
                var gate = MiningShape.Make(MiningShapeType.Square, 80, 1, 600, -210, 1, 0);
                w.Mining.Strike(gate, w.Player.Gate, w.Player.Backpack, new StrikeResult(w.Defs.Materials.Count), true, true);
                host.CameraCtl.ZoomIndex = 3;
                host.CameraCtl.LookAt(6, -1.7);
                yield return new WaitForSecondsRealtime(.75f);
                var count = front.ColonyButtonRect.Find("Loaded shortcut trips").GetComponent<Text>();
                Assert.IsFalse(count.gameObject.activeInHierarchy);
                var focusX = host.CameraCtl.FocusX;
                var focusY = host.CameraCtl.FocusY;
                // Moving an empty worker through the same gap is not a haul.
                void Cross()
                {
                    // Continue through the first full metre boundary beyond
                    // the opening so the chart includes an actual rail link.
                    for (int i = 0; i <= 36; ++i)
                    {
                        a.Motor.DrawFromX = a.Motor.X;
                        a.Motor.DrawFromY = a.Motor.Y;
                        a.Motor.X = 5.4 + i * .05;
                        a.Motor.Y = -2.5;
                        w.TickColony(1f / 60);
                    }
                }
                Cross();
                yield return null;
                Assert.Zero(w.ExpressTrips);
                Assert.IsFalse(count.gameObject.activeInHierarchy);
                a.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 150);
                Cross();
                yield return new WaitForSecondsRealtime(.3f);
                Assert.Greater(w.ExpressTrips, 0);
                Assert.IsTrue(count.gameObject.activeInHierarchy);
                Assert.IsFalse(count.raycastTarget || front.ColonyMapOpen);
                StringAssert.Contains("지름길", count.text);
                Assert.LessOrEqual(count.preferredWidth, count.rectTransform.rect.width + 1, count.text);
                string folder = GameBootstrap.Arg("-dmLobbyFrames");
                if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, "shortcut-live.png"));
                front.ToggleColonyMap();
                yield return new WaitForSecondsRealtime(.35f);
                Assert.IsTrue(front.ColonyChartRect.parent.Find("Shortcut key").gameObject.activeInHierarchy);
                var details = front.ColonyChartRect.parent.Find("Route details").GetComponent<Text>();
                StringAssert.Contains("운반 시간", details.text);
                StringAssert.Contains("수레", details.text);
                Assert.LessOrEqual(details.preferredWidth, details.rectTransform.rect.width + 1, details.text);
                Assert.AreEqual(focusX, host.CameraCtl.FocusX, .01);
                Assert.AreEqual(focusY, host.CameraCtl.FocusY, .01);
                Assert.IsTrue(host.IsPaused);
                if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, "shortcut-map.png"));
                front.CloseColonyMap();
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = previous; }
        }

        [UnityTest]
        public IEnumerator OnlyTheFirstLoadedCrossingShowsAManualCut()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                host.TogglePause();
                Assert.IsNull(GameObject.Find("Branch controls"));
                Assert.IsNull(GameObject.Find("Team cut"));

                // Stage a pair of short galleries. The player's own strike opens
                // the wall and an actual loaded worker crosses it in both directions.
                DebugWorldTools.Carve(w, 4, -2.5, 5.9, -1.7);
                DebugWorldTools.Carve(w, 6.1, -2.5, 8, -1.7);
                // Continuous games already start with one miner. Spawning a
                // second one unlocks orders independently of the first haul.
                Assert.AreEqual(1, w.Crew.Count);
                Assert.Zero(w.CrewSales);
                var worker = w.Crew.Workers[0];
                worker.Backpack.Clear();
                w.Nav.NodeOfFoot(5, -2.5, out int startX, out int startY);
                worker.Motor.PlaceAt(w.Nav, startX, startY);
                w.TickColony(1f / 60);
                var cut = MiningShape.Make(MiningShapeType.Square, 80, 1, 600, -210, 1, 0);
                w.Mining.Strike(cut, w.Player.Gate, w.Player.Backpack, new StrikeResult(w.Defs.Materials.Count), true, true);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.IsNull(GameObject.Find("CrewOrders"), "No order prompt before the first worker delivers");
                Assert.IsNull(GameObject.Find("Team cut"));
                Assert.Zero(w.Crosscuts);
                worker.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 150);
                for (int i = 0; i <= 48; i++)
                {
                    worker.Motor.X = 5.4 + Mathf.Min(i, 48 - i) * .05;
                    worker.Motor.Y = -2.5;
                    w.TickColony(1f / 60);
                }
                yield return new WaitForSecondsRealtime(.4f);
                Assert.AreEqual(1, w.PassageCount);
                Assert.AreEqual(1, w.Crosscuts);
                Assert.AreEqual(1, w.HaulChargeCount);
                Assert.IsNotNull(front.CrosscutToggle);
                Assert.IsTrue(front.CrosscutToggle.gameObject.activeInHierarchy);
                var orders = GameObject.Find("CrewOrders");
                Assert.IsNotNull(orders);
                var notice = System.Array.Find(orders.GetComponentsInChildren<Text>(), t => t.text.Contains("첫 운반"));
                Assert.IsNotNull(notice, "Opening the orders panel must not swallow the first charge");
                StringAssert.Contains("+1", notice.text);
                Assert.LessOrEqual(notice.preferredWidth, notice.rectTransform.rect.width + 1, notice.text);
                var button = front.CrosscutToggle.GetComponent<Button>();
                var label = button.GetComponentInChildren<Text>();
                StringAssert.Contains("1/3", label.text);
                Assert.LessOrEqual(label.preferredWidth, label.rectTransform.rect.width + 1, label.text);
                button.onClick.Invoke();
                Assert.IsFalse(w.CrosscutArmed);
                button.onClick.Invoke();
                Assert.IsTrue(w.CrosscutArmed);
                Assert.IsFalse(front.StagePageOpen || front.ColonyMapOpen);
                Assert.IsNull(GameObject.Find("Side work status"));
                Assert.IsNull(GameObject.Find("Colony roads"));
                string dir = GameBootstrap.Arg("-dmLobbyFrames");
                if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir, "field-single.png"));
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = previous; }
        }
    }
}
