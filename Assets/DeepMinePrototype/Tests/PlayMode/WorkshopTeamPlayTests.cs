using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class WorkshopTeamPlayTests
    {
        private static string Output => GameBootstrap.Arg("-dmLobbyFrames");

        private static void Shot(string name)
        {
            if (!string.IsNullOrWhiteSpace(Output)) ViewSize.Capture(Path.Combine(Output,"team-"+name+".png"));
        }

        private static void Trace(string line)
        {
            if (!string.IsNullOrWhiteSpace(Output))
                File.AppendAllText(Path.Combine(Output,"team-route.txt"), line + Environment.NewLine);
            Debug.Log("[Cart team] " + line);
        }

        private static void Press(string name)
        {
            Canvas.ForceUpdateCanvases();
            var target = GameObject.Find(name);
            Assert.IsNotNull(target,name);
            var button = target.GetComponent<Button>();
            Assert.IsNotNull(button,name);
            Assert.IsTrue(button.IsInteractable(),name);
            var rect = (RectTransform)target.transform;
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,name);
            Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),
                name + " blocked by " + hits[0].gameObject.name);
            ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerClickHandler);
        }

        // This companion scenario starts with a real settlement from the previous
        // shift. Only its cargo, cash, terrain, tools and roster are fixture data.
        // No material credits or route positions are injected into the live shift.
        private static void Prepare(GameWorld w)
        {
            WorkshopPlayTests.SettlePreviousShift(w,7200000);
            const double floor = -999.9;
            var stone = w.Defs.Materials.IdOf("Stone");
            w.Terrain.BeginBatch();
            try
            {
                for (int y=-100000; y < -99590; ++y)
                for (int x=778; x < 822; ++x)
                {
                    if (!w.Terrain.SetCell(x,y,stone)) w.Terrain.ReplaceCell(x,y,stone);
                }
                for (int y=-100020; y < -99990; ++y)
                for (int x=175; x < 1580; ++x) w.Terrain.SetCell(x,y,stone);
            }
            finally { w.Terrain.EndBatch(); }

            DebugWorldTools.Carve(w,1.8,floor,7.78,floor+2.4);
            DebugWorldTools.Carve(w,8.22,floor,14.5,floor+1.6);
            // No loose 10 cm ribbon of ore leading the miners back to the
            // divider: this portion of the haul road was dug to the stage floor.
            // Leave the far work face and the divider itself fully mineable.
            DebugWorldTools.Carve(w,8.22,-1000,12.85,floor+.1);
            DebugWorldTools.Carve(w,6.5,floor,7.78,-994.5);
            DebugWorldTools.Carve(w,8.22,floor,9.5,-994.5);
            DebugWorldTools.Carve(w,6.5,-996,9.5,-994.5);
            var post = w.Facilities.Add(FacilityKind.Outpost,4,floor,1,0,0);
            w.Upgrades.SetLevel("crew.recruit",1);
            w.Upgrades.SetLevel("player.range",20);
            w.Upgrades.SetLevel("crew.range",3);
            w.Wallet.Earn(2000000);
            while (w.Crew.Count < 4) DebugWorldTools.SpawnWorker(w,5.6,floor);
            foreach (var a in w.Crew.Workers)
            {
                a.Resume.skill=0;
                a.Resume.moveKmh=3;
                a.Resume.mineRate=1;
                a.Resume.maxStamina=200;
            }
            var worker = w.Crew.Workers[0];
            worker.Resume.skill=1;
            worker.Resume.mineRate=2;
            w.RestoreStage(14,true,800,-100000,post.id,true);
            w.SkipCommute = true;
            Assert.IsTrue(w.RenameStaff(worker,"두리"));
            Assert.IsTrue(w.Terrain.IsSolid(800,-99930));
            Assert.IsTrue(w.MakeGear(worker,StaffGear.Cart));
            Assert.IsFalse(w.CanMakeGear(worker,StaffGear.Cart));
        }

        private static IEnumerator Point(GameBootstrap host, Mouse mouse, double x, double y)
        {
            Vector2 target = host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(x,y,0));
            var pointer = new MouseState {position=target};
            InputSystem.QueueStateEvent(mouse,pointer);
            yield return null;
            Assert.IsFalse(host.Hud.PointerOverUi);
            InputSystem.QueueStateEvent(mouse,pointer.WithButton(MouseButton.Left,true));
            yield return null;
            InputSystem.QueueStateEvent(mouse,pointer.WithButton(MouseButton.Left,false));
            yield return null;
        }

        // Reject a mere empty return or a pickup on the post side. Only the
        // named driver's paid, loaded east-to-west crossing counts.
        private static IEnumerator PaidCrossing(GameWorld w, WorkerAgent driver, bool cut)
        {
            double deadline = w.Clock.SimTime + 60, next = 0;
            float limit = Time.realtimeSinceStartup + 70;
            string name = cut ? "shortcut" : "detour";
            int trips = w.CartTrips;
            long mass = w.CartGrams;
            int paid=0, needed=cut ? 2 : 1;
            bool driverCrossed=false;
            var others = new HashSet<int>();
            double[] prior = new double[w.Crew.Count];
            for (int i=0;i<prior.Length;i++) prior[i]=w.Crew.Workers[i].Motor.X;
            while (w.Clock.SimTime < deadline && Time.realtimeSinceStartup < limit)
            {
                yield return null;
                if (w.Clock.SimTime>=next)
                {
                    Trace(FormattableString.Invariant($"{name} t={w.Clock.SimTime:F2} {driver.State} at {driver.Motor.X:F2},{driver.Motor.Y:F2} bag={driver.Backpack.MassGrams} trips={w.CartTrips} relays={w.CrewRelayCount}"));
                    next=w.Clock.SimTime+.4;
                }
                for (int i=0;i<prior.Length;i++)
                {
                    var a=w.Crew.Workers[i];
                    var m=a.Motor;
                    double old=prior[i];
                    prior[i]=m.X;
                    if ((m.X < 8) == (old < 8)) continue;
                    if (cut ? m.Y >= -998 : m.Y < -996.3) continue;
                    if (a == driver && m.X >= 8)
                        Assert.IsTrue(a.Backpack.IsEmpty, "Outbound cart backtracked with ore from the sales side");
                    if (a!=driver)
                    {
                        if (others.Add(a.Id) && others.Count==1) Shot(name+"-coworker");
                    }
                    else if (m.X<8 && !a.Backpack.IsEmpty && a.State==WorkerState.ReturningToCamp && !driverCrossed)
                    {
                        driverCrossed = true;
                        trips=w.CartTrips;
                        mass=w.CartGrams;
                        Trace(FormattableString.Invariant($"{name} LOADED y={m.Y:F3} bag={a.Backpack.MassGrams} fill={a.Backpack.Fill01:P1}"));
                        Shot(name+(paid==0 ? "-driver" : "-again"));
                    }
                }
                if (driverCrossed && w.CartTrips>trips && w.CartGrams>mass)
                {
                    driverCrossed=false;
                    Trace(FormattableString.Invariant($"{name} PAID {w.CartGrams-mass}g firstDriver={w.FirstCartDriver}"));
                    if (++paid == needed) break;
                }
            }
            Trace($"{name} other workers crossed={others.Count} relays={w.CrewRelayCount}");
            if (paid != needed) Shot(name+"-failure");
            Assert.AreEqual(needed,paid,name+" requires one confirmed sale per loaded crossing");
            Assert.IsTrue(driver.IsCartDriver);
            Assert.AreSame(driver,w.Crew.CartDriver);
            Assert.AreEqual("두리",w.FirstCartDriver);
        }

        [UnityTest]
        public IEnumerator UpgradeWhileFourWorkThenOpenTheirShortcut()
        {
            bool previous = GameBootstrap.TestMode;
            bool background = Application.runInBackground;
            bool isolated = AutomationInput.Isolated;
            var behavior = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
#endif
            Mouse mouse = null;
            try
            {
                GameBootstrap.TestMode = true;
                Application.runInBackground = true;
                AutomationInput.Isolate(nameof(WorkshopTeamPlayTests));
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int frame=0;frame<24;frame++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
                var w = host.World;
                var front = host.Hud.Front;
                Prepare(w);
                yield return new WaitForSecondsRealtime(1.3f);
                Shot("office");
                Press("Open workshop");
                yield return new WaitForSecondsRealtime(.45f);
                Assert.IsTrue(front.WorkshopOpen);
                Shot("bench");
                Press("Dispatch crew");
                float limit = Time.realtimeSinceStartup + 12;
                while (!w.DispatchOnly && Time.realtimeSinceStartup < limit) yield return null;
                Assert.IsTrue(w.DispatchOnly);
                int run = w.StageRuns;
                var driver = w.Crew.CartDriver;
                Assert.AreSame(w.Crew.Workers[0],driver);
                // Give three miners an initial job at the remote face. No
                // scripted movements or reassignment during either leg.
                for (int i=1;i<w.Crew.Count;++i)
                {
                    w.Nav.NodeOfFoot(13.15+i*.3,-999.9,out int nx,out int ny);
                    w.Crew.SendToWork(w.Crew.Workers[i],nx,ny);
                }
                Assert.AreEqual(1,w.GearRank(driver,StaffGear.Cart));
                yield return new WaitForSecondsRealtime(.35f);
                Press("Watch crew");
                yield return new WaitForSecondsRealtime(.35f);
                host.CameraCtl.ZoomIndex = 4;
                host.CameraCtl.LookAt(8.7,-997.5);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsTrue(w.DispatchOnly);
                Shot("watch");
                mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix+"Team");
                Assert.IsNull(GameObject.Find("Cart stop"));
                int placements=driver.Motor.PlacementSerial;
                yield return PaidCrossing(w,driver,false);
                Assert.IsTrue(w.Terrain.IsSolid(800,-99930));
                Press("Field workshop button");
                limit = Time.realtimeSinceStartup + 60;
                while (w.DispatchOnly && !w.CanMakeGear(driver,StaffGear.Cart) &&
                       Time.realtimeSinceStartup<limit) yield return null;
                Assert.IsTrue(w.CanMakeGear(driver,StaffGear.Cart));
                yield return new WaitForSecondsRealtime(.5f);
                var expected = w.Wallet.BalanceCents - w.GearPrice(driver,StaffGear.Cart);
                Press("Craft gear");
                Assert.AreEqual(expected,w.Wallet.BalanceCents);
                Assert.AreEqual(2,w.GearRank(driver,StaffGear.Cart));
                Assert.IsTrue(w.DispatchOnly);
                yield return new WaitForSecondsRealtime(.45f);
                Shot("upgraded");
                Press("Watch crew");
                yield return new WaitForSecondsRealtime(.35f);
                Press("Join field");
                yield return new WaitForSecondsRealtime(.45f);
                Assert.IsFalse(w.DispatchOnly);
                Assert.AreEqual(run,w.StageRuns);
                host.CameraCtl.ZoomIndex = 4;
                host.CameraCtl.LookAt(8.7,-997.5);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsTrue(w.Terrain.IsSolid(800,-99930));
                long strikes=w.Player.LifetimeStrikes;
                int relays=w.CrewRelayCount;
                yield return Point(host,mouse,8.005,-999.295);
                limit = Time.realtimeSinceStartup+10;
                while (w.Terrain.IsSolid(800,-99930) && Time.realtimeSinceStartup < limit) yield return null;
                Assert.Greater(w.Player.LifetimeStrikes,strikes);
                Assert.IsFalse(w.Terrain.IsSolid(800,-99930));
                yield return null;
                Shot("opening");
                yield return PaidCrossing(w,driver,true);
                Assert.Greater(w.CrewRelayCount,relays,"No bags were handed over after opening the shortcut");
                Assert.AreEqual(placements,driver.Motor.PlacementSerial);
                Assert.AreEqual(run,w.StageRuns);
            }
            finally
            {
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
#endif
                InputSystem.settings.backgroundBehavior = behavior;
                if (!isolated) AutomationInput.Release();
                Application.runInBackground = background;
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
