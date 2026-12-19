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
    public sealed class WorkshopPlayTests
    {
        private static string Output => GameBootstrap.Arg("-dmLobbyFrames");

        private static void Shot(string name)
        {
            if (!string.IsNullOrWhiteSpace(Output)) ViewSize.Capture(Path.Combine(Output,"cart-"+name+".png"));
        }

        private static void Trace(string line)
        {
            if (!string.IsNullOrWhiteSpace(Output))
                File.AppendAllText(Path.Combine(Output,"cart-route.txt"), line + Environment.NewLine);
            Debug.Log("[Cart route] " + line);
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

        // An ordinary settlement supplies the starting materials. The test
        // never edits workshop stocks, upgrade experience or hauling counters.
        internal static void SettlePreviousShift(GameWorld w, long grams)
        {
            if (w.StagePhase == StagePhase.Hub) w.StartStage();
            w.Upgrades.SetLevel("player.backpack",15);
            w.ApplyPlayerStats();
            var stone = w.Defs.Materials.IdOf("Stone");
            long unit = w.Defs.Materials.Get(stone).MassGrams;
            w.Player.Backpack.Add(stone,(grams+unit-1)/unit,unit);
            var receipt = w.SellBackpack(w.Player,w.StageSalePoint);
            Assert.GreaterOrEqual(receipt.GramsSold,grams);
        }

        // A controlled late-game save: one worker so no second worker can open the
        // test wall. The outpost and mine face share one level. The only initial
        // connection climbs 3.9 m above that level and returns down a second shaft.
        private static void Prepare(GameWorld w)
        {
            SettlePreviousShift(w,2400000);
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
                for (int x=175; x < 1280; ++x) w.Terrain.SetCell(x,y,stone);
            }
            finally { w.Terrain.EndBatch(); }

            DebugWorldTools.Carve(w,1.8,floor,7.78,floor+2.4);
            DebugWorldTools.Carve(w,8.22,floor,12,floor+1.6);
            DebugWorldTools.Carve(w,8.22,-1000,10.5,floor+.1);
            DebugWorldTools.Carve(w,6.5,floor,7.78,-994.5);
            DebugWorldTools.Carve(w,8.22,floor,9.5,-994.5);
            DebugWorldTools.Carve(w,6.5,-996,9.5,-994.5);
            var post = w.Facilities.Add(FacilityKind.Outpost,4,floor,1,0,0);
            w.Upgrades.SetLevel("crew.recruit",1);
            w.Upgrades.SetLevel("player.range",20);
            w.Upgrades.SetLevel("player.backpack",15);
            w.Wallet.Earn(500000);
            if (w.Crew.Count == 0) DebugWorldTools.SpawnWorker(w,5.6,floor);
            var worker = w.Crew.Workers[0];
            worker.Resume.mineRate = 2;
            worker.Resume.moveKmh = 3;
            worker.Resume.maxStamina = 200;
            w.RestoreStage(14,true,800,-100000,post.id,true);
            w.SkipCommute = true;
            Assert.IsTrue(w.RenameStaff(worker,"두리"));
            Assert.IsTrue(w.Terrain.IsSolid(800,-99930));
        }

        // Distances are measured between the same two vertical lines each time,
        // excluding the time spent at the face and selling. Loaded legs only.
        private sealed class Leg
        {
            private const double Entry = 9.6, Exit = 6.4;
            public double Distance, Seconds, CrossingY;
            public bool Complete;
            private bool tracking, crossed;
            public bool LoadedJourney => tracking;
            private double x, y, t;

            public void Sample(GameWorld w, WorkerAgent driver, string picture)
            {
                if (Complete) return;
                var m = driver.Motor;
                double now = w.Clock.SimTime;
                if (!tracking && driver.State == WorkerState.ReturningToCamp &&
                    m.X >= Entry && !driver.Backpack.IsEmpty)
                    tracking = true;
                else if (tracking && x > Exit)
                {
                    double dx = m.X - x, dy = m.Y - y;
                    double from = x > Entry ? (dx < 0 ? Math.Min(1,(Entry-x)/dx) : 1) : 0;
                    double to = m.X < Exit ? (Exit-x)/dx : 1;
                    Distance += Math.Sqrt(dx*dx + dy*dy) * (to-from);
                    Seconds += (now-t) * (to-from);
                    if (!crossed && x >= 8 && m.X < 8)
                    {
                        Assert.IsFalse(driver.Backpack.IsEmpty,"Crossed wall with empty cart");
                        CrossingY = y + (8-x) / dx * dy;
                        crossed = true;
                        if (picture != null) Shot(picture);
                    }
                    if (m.X <= Exit && crossed) Complete = true;
                }
                x = m.X;
                y = m.Y;
                t = now;
            }
        }

        private static IEnumerator Deliveries(GameWorld w, bool cut, List<Leg> samples)
        {
            var driver = w.Crew.CartDriver;
            Assert.IsNotNull(driver);
            string phase = cut ? "shortcut" : "detour";
            double deadline = w.Clock.SimTime + 90;
            float limit = Time.realtimeSinceStartup + 100;
            string frames = GameBootstrap.Arg("-dmCartFrames");
            int frame = 100;
            double nextFrame = 0;
            int priorTrips = w.CartTrips;
            long priorMass = w.CartGrams;
            double nextLog = 0;
            var leg = new Leg();
            bool loadingShot = false;
            while (samples.Count < 2 && w.Clock.SimTime < deadline && Time.realtimeSinceStartup < limit)
            {
                yield return null;
                var m = driver.Motor;
                if (!loadingShot && m.X > 10 && driver.State == WorkerState.Mining && !driver.Backpack.IsEmpty)
                {
                    Shot(phase+"-loading");
                    loadingShot = true;
                }
                if (w.Clock.SimTime >= nextLog)
                {
                    Trace(FormattableString.Invariant($"{phase} t={w.Clock.SimTime:F2} pos=({m.X:F2},{m.Y:F2}) {driver.State} {m.Mode} bag={driver.Backpack.MassGrams} stamina={driver.Stamina:F1} trips={w.CartTrips}"));
                    nextLog = w.Clock.SimTime + 2;
                }
                leg.Sample(w,driver,phase+"-"+(samples.Count+1));
                if (!string.IsNullOrWhiteSpace(frames) && samples.Count==0 && leg.LoadedJourney &&
                    m.X>=5.9 && m.X<=10.2 && !driver.Backpack.IsEmpty && w.Clock.SimTime>=nextFrame)
                {
                    string file = phase+"-"+(frame++).ToString("D4")+".png";
                    ViewSize.Capture(Path.Combine(frames,file));
                    Trace(FormattableString.Invariant($"FRAME {file} t={w.Clock.SimTime:F3} x={m.X:F3} y={m.Y:F3}"));
                    nextFrame = w.Clock.SimTime+.08;
                }
                if (w.CartTrips <= priorTrips) continue;
                Assert.Greater(w.CartGrams,priorMass);
                priorMass = w.CartGrams;
                priorTrips = w.CartTrips;
                // A return already in progress at the instant of the strike can
                // legally finish on its old route. Count only full, fresh legs.
                if (leg.Complete && (!cut || leg.CrossingY < -998))
                {
                    Assert.IsTrue(cut || leg.CrossingY >= -996.2, "A loaded cart walked through a solid wall");
                    samples.Add(leg);
                    Trace(FormattableString.Invariant($"SALE {phase} #{samples.Count} crossingY={leg.CrossingY:F3} length={leg.Distance:F3}m time={leg.Seconds:F3}s totalGrams={priorMass}"));
                }
                leg = new Leg();
            }
            if (samples.Count < 2) Shot(phase+"-failure");
            Assert.AreEqual(2,samples.Count,phase + " did not deliver twice through expected passage, " +
                driver.State + " at " + driver.Motor.X + ", " + driver.Motor.Y + ", trips " + w.CartTrips);
        }

        [UnityTest]
        public IEnumerator DispatchCraftJoinAndMineShortcut()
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
                AutomationInput.Isolate(nameof(WorkshopPlayTests));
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
                Press("Office worker 1");
                yield return new WaitForSecondsRealtime(.6f);
                Assert.IsTrue(front.StaffOpen);
                Press("Staff gear");
                yield return new WaitForSecondsRealtime(.45f);
                Assert.IsTrue(front.WorkshopOpen);
                Shot("bench");
                var driver = w.Crew.Workers[0];
                Press("Gear Cart");
                var cash = w.Wallet.BalanceCents;
                Press("Craft gear");
                Assert.AreEqual(1,w.GearRank(driver,StaffGear.Cart));
                Assert.IsTrue(w.Wallet.BalanceCents < cash);
                yield return new WaitForSecondsRealtime(.4f);
                Shot("built");
                Press("Dispatch crew");
                float limit = Time.realtimeSinceStartup + 12;
                while (!w.DispatchOnly && Time.realtimeSinceStartup < limit) yield return null;
                Assert.IsTrue(w.DispatchOnly);
                int run = w.StageRuns;
                Assert.AreSame(driver,w.Crew.CartDriver);
                // Give the miner a job once. All deliveries and subsequent
                // returns to the face must work without any player guidance.
                w.Nav.NodeOfFoot(11.5,-999.9,out int nx,out int ny);
                w.Crew.SendToWork(driver,nx,ny);
                double t = w.Clock.SimTime;
                yield return new WaitForSecondsRealtime(.4f);
                Assert.Greater(w.Clock.SimTime,t,"Mine simulation stopped in workshop");
                Shot("working");
                Assert.IsTrue(w.DispatchOnly);
                Press("Join crew");
                limit = Time.realtimeSinceStartup + 10;
                while ((w.DispatchOnly || front.WorkshopOpen) && Time.realtimeSinceStartup < limit) yield return null;
                Assert.IsFalse(w.DispatchOnly);
                Assert.AreEqual(run,w.StageRuns);
                Assert.AreSame(driver,w.Crew.CartDriver);
                host.CameraCtl.ZoomIndex = 4;
                host.CameraCtl.LookAt(7.6,-997.5);
                yield return new WaitForSecondsRealtime(.45f);
                Shot("joined");
                mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Shortcut");
                Assert.IsNull(GameObject.Find("Cart stop"));

                var before = new List<Leg>();
                yield return Deliveries(w,false,before);
                Assert.IsTrue(w.Terrain.IsSolid(800,-99930),"Crew removed the fixture wall");
                Assert.IsNotEmpty(w.FirstCartDriver);
                int oldPlacements = driver.Motor.PlacementSerial;
                long priorStrikes = w.Player.LifetimeStrikes;
                Vector2 target = host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(8.005,-999.295,0));
                var pointer = new MouseState {position=target};
                InputSystem.QueueStateEvent(mouse,pointer);
                yield return null;
                Assert.IsFalse(host.Hud.PointerOverUi);
                InputSystem.QueueStateEvent(mouse,pointer.WithButton(MouseButton.Left,true));
                yield return null;
                InputSystem.QueueStateEvent(mouse,pointer.WithButton(MouseButton.Left,false));
                limit = Time.realtimeSinceStartup + 10;
                while (w.Terrain.IsSolid(800,-99930) && Time.realtimeSinceStartup < limit) yield return null;
                Shot("strike");
                Assert.Greater(w.Player.LifetimeStrikes,priorStrikes,w.Player.LastFailKey);
                Assert.IsFalse(w.Terrain.IsSolid(800,-99930),"The player's mouse click must make the opening");
                var after = new List<Leg>();
                yield return Deliveries(w,true,after);
                double detour = (before[0].Distance+before[1].Distance)*.5;
                double shortcut = (after[0].Distance+after[1].Distance)*.5;
                Trace(FormattableString.Invariant($"BEFORE={detour:F3}m AFTER={shortcut:F3}m REDUCTION={100*(1-shortcut/detour):F1}% driver={w.FirstCartDriver}"));
                Assert.Less(shortcut,detour*.8);
                Assert.AreEqual(oldPlacements,driver.Motor.PlacementSerial,"Cart driver was teleported");
                Assert.AreEqual(run,w.StageRuns,"Joining the crew must not start another shift");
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
        [UnityTest]
        public IEnumerator ProcessSelectedMaterialsAtTheDepot()
        {
            bool previous = GameBootstrap.TestMode;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if(host.IsPaused) host.TogglePause();
                var w=host.World;
                w.RestoreStage(1,false,540,0,0);
                const int food=0, scrap=12, wire=13, polish=15, shard=21, tools=23;
                foreach (int id in new[] {food,scrap,shard,tools}) Assert.IsTrue(w.AddSupply(id,2));
                int iron=w.GearStock(0), copper=w.GearStock(1), crystal=w.GearStock(2);
                yield return new WaitForSecondsRealtime(1.5f);
                host.Hud.Front.StageHubPress(2);
                yield return new WaitForSecondsRealtime(.65f);
                Press("Draw supplies");
                yield return null;
                Press("Material supplies");
                yield return null;
                Assert.IsNull(GameObject.Find("Preview materials"),"Only one eligible stack");
                Assert.IsTrue(w.AddSupply(wire,3));
                Assert.IsTrue(w.AddSupply(polish,1));
                Press("Supply "+tools);
                yield return null;
                Press("Preview materials");
                yield return null;
                Assert.IsFalse(GameObject.Find("Supply "+tools).GetComponent<Button>().IsInteractable());
                Press("Preview materials"); // Cancel
                yield return null;
                Assert.AreEqual(iron,w.GearStock(0));
                Assert.AreEqual(2,w.SupplyCount(scrap));
                Press("Preview materials");
                yield return null;
                Press("Supply "+wire); // Keep all three wires
                yield return null;
                Shot("materials-preview");
                StringAssert.Contains("3",GameObject.Find("Confirm materials").GetComponent<UiButtonFx>().Owner.Label.text);
                Press("Confirm materials");
                yield return null;
                Assert.AreEqual(iron+10,w.GearStock(0));
                Assert.AreEqual(copper+1,w.GearStock(1));
                Assert.AreEqual(crystal+1,w.GearStock(2));
                Assert.Zero(w.SupplyCount(scrap));
                Assert.Zero(w.SupplyCount(polish));
                Assert.AreEqual(3,w.SupplyCount(wire));
                foreach (int id in new[] {food,shard,tools}) Assert.AreEqual(2,w.SupplyCount(id));
                Assert.IsFalse(GameObject.Find("Confirm materials").GetComponent<Button>().IsInteractable());
                Assert.IsNull(GameObject.Find("Use supply"));
                Shot("materials-receipt");
                Press("Preview materials"); // Back to the inspected tool
                yield return null;
                Assert.IsNull(GameObject.Find("Preview materials"));
                Press("Use supply");
                Assert.AreEqual(1,w.SupplyCount(tools),"Explicit single processing still works");
            }
            finally { GameBootstrap.TestMode=previous; }
        }

        [UnityTest]
        public IEnumerator WorkshopKeepsWorkingWhileCrewMines()
        {
            bool previous = GameBootstrap.TestMode;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int frame=0;frame<24;frame++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                SettlePreviousShift(w,1800000);
                w.RestoreStage(2,true,540,-1000,0);
                w.SkipCommute = true;
                // The second recipe needs real work and more copper from this shift.
                w.Wallet.Earn(2000000);
                w.Upgrades.SetLevel("crew.recruit",1);
                w.Upgrades.SetLevel("crew.range",10);
                for (int i=w.Crew.Count;i<7;i++) DebugWorldTools.SpawnWorker(w,4+i*.25,0);
                Assert.IsTrue(w.RenameStaff(w.Crew.Workers[0],"두리"));
                yield return new WaitForSecondsRealtime(1.35f);
                Shot("crew-office");
                Press("Open workshop");
                yield return new WaitForSecondsRealtime(.5f);
                Press("Gear roster");
                // The graphic raycaster needs a canvas render after activating
                // a different page. Keep real click and occlusion checks.
                yield return new WaitForSecondsRealtime(.25f);
                Press("Gear page forward");
                yield return null;
                Assert.IsNotNull(GameObject.Find("Gear cell 1 Cart"));
                Assert.IsNull(GameObject.Find("Gear cell 2 Cart"));
                Press("Gear page back");
                yield return null;
                Press("Gear cell 1 Cart");
                yield return new WaitForSecondsRealtime(.25f);
                var driver = w.Crew.Workers[0];
                Press("Craft gear");
                Assert.AreEqual(1,w.GearRank(driver,StaffGear.Cart));
                Assert.IsFalse(w.CanMakeGear(driver,StaffGear.Cart));
                yield return new WaitForSecondsRealtime(.25f);
                Press("Dispatch crew");
                float limit = Time.realtimeSinceStartup + 12;
                while (!w.DispatchOnly && Time.realtimeSinceStartup < limit) yield return null;
                Assert.IsTrue(w.DispatchOnly);
                int run = w.StageRuns;
                long before = w.Terrain.TotalCellsRemoved;
                long playerStrikes = w.Player.LifetimeStrikes;
                yield return new WaitForSecondsRealtime(.5f);
                Assert.AreSame(w.Crew.Workers[0],w.Crew.CartDriver);
                float ordinary = w.CarryDrain(w.Crew.Workers[1]);
                Assert.Greater(ordinary,0);
                Assert.AreEqual(ordinary*.8f,w.CarryDrain(w.Crew.CartDriver),.0001f);
                host.SetSpeed(4);
                double started = w.Clock.SimTime;
                limit = Time.realtimeSinceStartup + 25;
                while (w.DispatchOnly && !w.CanMakeGear(driver,StaffGear.Cart) && Time.realtimeSinceStartup < limit) yield return null;
                host.SetSpeed(1);
                Assert.Greater(w.Terrain.TotalCellsRemoved,before,"Workers did not mine during crafting");
                Assert.AreEqual(playerStrikes,w.Player.LifetimeStrikes);
                Assert.IsTrue(host.Hud.Front.WorkshopOpen);
                Assert.IsTrue(w.DispatchOnly);
                // Allow the recipe display to reflect the most recent sale.
                yield return new WaitForSecondsRealtime(.45f);
                Trace(FormattableString.Invariant($"Crew sales after {w.Clock.SimTime-started:F2} game seconds: {w.GearStock(0)} iron, {w.GearStock(1)} copper, {w.GearStock(2)} crystal"));
                Assert.IsTrue(w.CanMakeGear(driver,StaffGear.Cart));
                Shot("crew-ready");
                var after = new int[3];
                for (int i=0;i<3;i++) after[i] = w.GearStock(i) - w.GearPart(driver,StaffGear.Cart,i);
                var expected = w.Wallet.BalanceCents - w.GearPrice(driver,StaffGear.Cart);
                Press("Craft gear");
                Assert.AreEqual(2,w.GearRank(driver,StaffGear.Cart));
                Assert.AreEqual(ordinary*.6f,w.CarryDrain(w.Crew.CartDriver),.0001f);
                Assert.AreEqual(ordinary,w.CarryDrain(w.Crew.Workers[1]),.0001f);
                Assert.AreEqual(expected,w.Wallet.BalanceCents);
                for (int i=0;i<3;i++) Assert.AreEqual(after[i],w.GearStock(i));
                yield return new WaitForSecondsRealtime(.6f);
                Shot("crew-workshop");
                Press("Watch crew");
                yield return new WaitForSecondsRealtime(.55f);
                Assert.IsFalse(host.Hud.Front.WorkshopOpen);
                Assert.IsTrue(w.DispatchOnly);
                Assert.IsTrue(w.Player.StageHidden);
                Shot("crew-watch");
                Press("Field workshop button");
                yield return new WaitForSecondsRealtime(.45f);
                Assert.IsTrue(host.Hud.Front.WorkshopOpen);
                Assert.IsTrue(w.DispatchOnly);
                Assert.AreEqual(run,w.StageRuns);
                Press("Join crew");
                yield return new WaitForSecondsRealtime(.65f);
                Assert.IsFalse(w.DispatchOnly);
                Assert.IsFalse(host.Hud.Front.WorkshopOpen);
                Assert.AreEqual(run,w.StageRuns);
                Assert.AreEqual(7,w.Crew.Count);
                Shot("crew-joined");
                limit = Time.realtimeSinceStartup + 20;
                while (w.CartTrips==0 && Time.realtimeSinceStartup < limit) yield return null;
                Assert.AreEqual("두리",w.FirstCartDriver);
                w.RequestStageEnd();
                limit = Time.realtimeSinceStartup + 25;
                while (w.StagePhase!=StagePhase.Hub && Time.realtimeSinceStartup < limit) yield return null;
                Assert.AreEqual(StagePhase.Hub,w.StagePhase);
                Assert.IsFalse(w.DispatchRun);
                var save = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w,null)));
                Assert.AreEqual("두리",save.workshop.firstDriver);
                int trips=w.CartTrips;
                long grams=w.CartGrams;
                int hauls=w.Crew.Workers[0].CartHauls;
                long personal=w.Crew.Workers[0].CartHaulGrams;
                Assert.Greater(hauls,0);
                Assert.Greater(personal,0);
                SaveSystem.Apply(w,save);
                Assert.AreEqual(2,w.GearRank(w.Crew.Workers[0],StaffGear.Cart));
                Assert.AreEqual("두리",w.FirstCartDriver);
                Assert.AreEqual(trips,w.CartTrips);
                Assert.AreEqual(grams,w.CartGrams);
                Assert.AreEqual(hauls,w.Crew.Workers[0].CartHauls);
                Assert.AreEqual(personal,w.Crew.Workers[0].CartHaulGrams);
                Assert.IsFalse(w.DispatchRun);
            }
            finally { GameBootstrap.TestMode = previous; }
        }

    }
}
