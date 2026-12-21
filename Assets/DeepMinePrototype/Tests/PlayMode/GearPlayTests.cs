using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class GearPlayTests
    {
        private static string Folder => GameBootstrap.Arg("-dmLobbyFrames");
        private static void Shot(string name)
        {
            if (!string.IsNullOrEmpty(Folder)) ViewSize.Capture(Path.Combine(Folder,"gear-"+name+".png"));
        }
        private static void Trace(string message)
        {
            if (!string.IsNullOrEmpty(Folder))
                File.AppendAllText(Path.Combine(Folder,"career.txt"),message + Environment.NewLine);
            Debug.Log("[Gear] " + message);
        }

        private static void Press(string name)
        {
            var target = GameObject.Find(name);
            Assert.IsNotNull(target,name);
            Press(target.GetComponent<RectTransform>());
        }

        private static void Press(RectTransform rect)
        {
            Canvas.ForceUpdateCanvases();
            Assert.IsNotNull(rect);
            var button = rect.GetComponent<Button>();
            Assert.IsNotNull(button,rect.name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),rect.name);
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,rect.name);
            Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),
                rect.name+" blocked by "+hits[0].gameObject.name);
            ExecuteEvents.Execute(rect.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        }

        // Start at the final post. Only the approach to the reservoir and
        // the unsold stone load from the previous dig are prepared. The
        // extraction, equipment, training, deliveries and return use live rules.
        private static void ReachWell(GameWorld w)
        {
            w.RestoreStage(13,true,800,-90000,0);
            w.StageUnlocked = 14;
            w.SkipCommute = true;
            w.Wallet.Earn(5000000);
            w.Upgrades.SetLevel("player.backpack",15);
            // RestoreStage parks the crew out of sight. Complete the normal load
            // so the continuous mine restores the starter and builds the next post.
            if (w.ContinuousMining)
            {
                SaveSystem.Apply(w,SaveSystem.Capture(w,null));
                Assert.IsFalse(w.Crew.Workers[0].StageHidden);
            }
            w.StartStage();
            Assert.AreEqual(14,w.StageNumber);
            Assert.IsFalse(w.StageCleared);
            var stone = w.Defs.Materials.IdOf("Stone");
            long unit = w.Defs.Materials.Get(stone).MassGrams;
            w.Player.Backpack.Add(stone,(24000000+unit-1)/unit,unit);
            var receipt = w.SellBackpack(w.Player,w.StageSalePoint);
            Assert.GreaterOrEqual(receipt.GramsSold,24000000);
            DebugWorldTools.Carve(w,3,-999.9,13,-996);
            w.Nav.NodeOfFoot(8,-999.9,out int nx,out int ny);
            w.Player.Motor.Teleport(w.Nav,nx,ny);
            long y=w.StageFloorCellY;
            w.Terrain.BeginBatch();
            try { w.Terrain.SetCell(800,y,w.Defs.Materials.IdOf("Soil")); }
            finally { w.Terrain.EndBatch(); }
            var strike=MiningShape.Make(MiningShapeType.Square,1,1,800,y,0,-1);
            var result=w.Mining.Strike(strike,w.Player.Gate,w.Player.Backpack,new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(1,result.Removed);
            w.OnStrikeCompleted(w.Player,strike,result);
            Assert.IsTrue(w.OilFieldReached && w.StageCleared);
            w.RequestStageEnd();
        }

        private static void Hire(GameWorld w)
        {
            w.Upgrades.SetLevel("crew.recruit",1);
            w.Upgrades.SetLevel("crew.range",20);
            string[] names={"두리","보리","돌이","모래","새싹"};
            // The starter keeps working at the surface in a continuous mine.
            // This fixture only has the final post, with no shaft through the first 900 m.
            if (w.ContinuousMining)
            {
                Assert.IsTrue(w.FindStandNodeNear(8,-899.5,out int x,out int y));
                foreach (var a in w.Crew.Workers) Assert.IsTrue(w.Crew.TeleportTo(a,x,y));
            }
            while(w.Crew.Count<names.Length) DebugWorldTools.SpawnWorker(w,8,-900);
            for(int i=0;i<names.Length;i++) w.RenameStaff(w.Crew.Workers[i],names[i]);
        }

        private static void EnsureCrewWorking(GameWorld w)
        {
            if (!w.ContinuousMining) Press("Dispatch crew");
            else
            {
                Assert.IsNull(GameObject.Find("Dispatch crew"));
                Assert.IsNotNull(GameObject.Find("Watch crew"));
                Assert.IsTrue(w.MineRunning && w.Player.StageHidden);
            }
            Assert.IsTrue(w.DispatchOnly);
        }

        private static void Summary(GameWorld w,string title)
        {
            string s=FormattableString.Invariant($"{title} t={w.Clock.SimTime:F2} trips={w.CartTrips} relays={w.CrewRelayCount} cells={w.Terrain.TotalCellsRemoved} cash={w.Wallet.BalanceCents}");
            foreach(var a in w.Crew.Workers)
            {
                var g=a.EquippedGear;
                s+=FormattableString.Invariant($" | {a.Name(true)} {g}+{w.GearRank(a,g)} xp={w.GearXP(a,g)}/{w.GearNeed(a,g)} total={w.GearTotal(a,g)} proof={w.GearProof(a,g)} hits={a.LifetimeStrikes} loads={a.CartHauls} coworkerSales={a.Loadout?.deliveredByCrew??0} at={a.Motor.X:F1},{a.Motor.Y:F1}");
            }
            Trace(s);
        }

        [UnityTest]
        public IEnumerator TrainTheNextMinerAfterOil()
        {
            bool previous = GameBootstrap.TestMode;
            bool oldMotion = DeviceSettings.ReduceMotion;
            bool oldFocus = Application.runInBackground;
            try
            {
                GameBootstrap.TestMode=true;
                Application.runInBackground=true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if(host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
                DeviceSettings.ReduceMotion=false;
                var w=host.World;
                var front=host.Hud.Front;
                ReachWell(w);
                yield return new WaitForSecondsRealtime(1.55f);
                Assert.IsTrue(w.CanInstallOilPipe);
                Hire(w);
                yield return new WaitForSecondsRealtime(.6f);
                Shot("oil-ready");
                Press(front.OilInstallRect);
                float limit=Time.realtimeSinceStartup+30; // Includes the 15.2-second mine descent.
                while(!front.OilEndingFinished && Time.realtimeSinceStartup<limit) yield return null;
                Assert.IsTrue(front.OilEndingFinished && w.OilPipeInstalled);
                Shot("ending");
                Press(front.OilContinueRect);
                yield return new WaitForSecondsRealtime(.6f);
                Shot("office");
                Press("Open workshop");
                yield return new WaitForSecondsRealtime(.35f);
                Assert.IsNull(GameObject.Find("Shared cart"));
                Assert.IsNotNull(GameObject.Find("Gear Pick"));
                yield return new WaitForSecondsRealtime(.22f);
                Shot("entry");
                var team=w.Crew.Workers;
                var picks=team[0];
                var pupil=team[4];
                var roles=new[]{ StaffGear.Pick, StaffGear.Survey, StaffGear.Cart, StaffGear.Cart, StaffGear.Pick };
                for (int i=0;i<roles.Length;i++)
                {
                    if (i>0) Press("Gear next");
                    Press("Gear "+roles[i]);
                    yield return null;
                    if (i==4) break;
                    Press("Craft gear");
                    Assert.AreEqual(1,w.GearRank(team[i],roles[i]));
                    Assert.AreEqual("+1",GameObject.Find("Grade "+roles[i]).GetComponent<Text>().text);
                    StringAssert.Contains("+1",GameObject.Find("Gear result").GetComponent<Text>().text);
                    yield return new WaitForSecondsRealtime(.25f);
                    Shot("tool-"+i);
                }
                Press("Gear roster");
                yield return new WaitForSecondsRealtime(.25f);
                Assert.IsNotNull(GameObject.Find("Gear cell 2 Survey"));
                Assert.IsNotNull(GameObject.Find("Gear cell 5 Cart"));
                Shot("roster");
                Press("Gear cell 1 Pick");
                yield return null;
                Assert.AreEqual("+1",GameObject.Find("Grade Pick").GetComponent<Text>().text);
                Assert.IsNull(GameObject.Find("Gear result"));
                Summary(w,"equipped");
                var startTime=w.Clock.SimTime;
                EnsureCrewWorking(w);
                Assert.AreEqual(2,w.Crew.ActiveCarts);
                long strikes=w.Player.LifetimeStrikes;
                int shift=w.StageRuns;
                yield return new WaitForSecondsRealtime(.35f);
                Press("Watch crew");
                yield return new WaitForSecondsRealtime(.5f);
                // Watch crew already follows the selected worker. LookAt would
                // detach the camera and leave a moving miner outside the cull rect.
                Assert.AreSame(picks,host.CameraCtl.ObservedWorker);
                host.CameraCtl.ZoomIndex=4;
                yield return new WaitForSecondsRealtime(.35f);
                Shot("field");
                Press("Field workshop button");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsNotNull(GameObject.Find("Equipment page"));
                yield return new WaitForSecondsRealtime(.22f);
                host.SetSpeed(4);
                limit=Time.realtimeSinceStartup+105;
                bool mastered=false;
                double next=0;
                while(w.DispatchOnly && Time.realtimeSinceStartup<limit)
                {
                    yield return null;
                    if(w.Clock.SimTime>=next) { Summary(w,"work"); next=w.Clock.SimTime+10; }
                    if (!mastered && w.CanMakeGear(picks,StaffGear.Pick))
                    {
                        yield return new WaitForSecondsRealtime(.31f);
                        int prior=w.GearLevel(picks,StaffGear.Pick);
                        Press("Craft gear");
                        Assert.AreEqual(prior+1,w.GearRank(picks,StaffGear.Pick));
                        Assert.AreEqual("+"+(prior+1),GameObject.Find("Grade Pick").GetComponent<Text>().text);
                        StringAssert.Contains("+"+prior+" → +"+(prior+1),GameObject.Find("Gear result").GetComponent<Text>().text);
                        Summary(w,"upgrade");
                        yield return new WaitForSecondsRealtime(.45f);
                        Shot("rank-"+(prior+1));
                        // Check the same worker in the field at both camera
                        // scales, then reopen their bench without changing jobs.
                        Press("Watch crew");
                        float inspectUntil=Time.realtimeSinceStartup+3;
                        while (!picks.IsSwinging && Time.realtimeSinceStartup<inspectUntil)
                            yield return null;
                        host.SetSpeed(1);
                        host.CameraCtl.ZoomIndex=4;
                        Assert.AreSame(picks,host.CameraCtl.ObservedWorker);
                        yield return null;
                        yield return null;
                        Assert.IsTrue(picks.Visible,"The selected miner must be on screen");
                        Shot("field-rank-"+(prior+1));
                        string expectedPick = "Tunnel pick "+(prior+1);
                        Assert.IsTrue(Array.Exists(UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None),
                            r=>r.sprite!=null && r.sprite.texture.name==expectedPick),expectedPick);
                        yield return new WaitForSecondsRealtime(.27f);
                        Shot("field-swing-"+(prior+1));
                        host.CameraCtl.ZoomIndex=5;
                        yield return null;
                        yield return null;
                        Shot("overview-rank-"+(prior+1));
                        host.CameraCtl.ZoomIndex=4;
                        Press("Field workshop button");
                        yield return new WaitForSecondsRealtime(.3f);
                        Assert.AreEqual("+"+(prior+1),GameObject.Find("Grade Pick").GetComponent<Text>().text);
                        host.SetSpeed(4);
                        mastered=prior==2;
                    }
                    if (mastered && team[2].Loadout.deliveredByCrew>0 && team[3].Loadout.deliveredByCrew>0) break;
                }
                Summary(w,"before joining");
                Assert.IsTrue(mastered,"A working specialist should have a chance to finish a career");
                Assert.IsTrue(w.DispatchOnly);
                Assert.AreEqual(1,w.GearMasters(StaffGear.Pick));
                Assert.AreEqual(strikes,w.Player.LifetimeStrikes);
                Assert.Greater(team[2].CartHauls,0);
                Assert.Greater(team[3].CartHauls,0);
                Assert.Greater(team[2].Loadout.deliveredByCrew,0);
                Assert.Greater(team[3].Loadout.deliveredByCrew,0);
                Assert.Greater(w.CrewRelayCount,0);
                Assert.Greater(w.GearTotal(team[1],StaffGear.Survey),0);
                Assert.Greater(w.Clock.SimTime,startTime);
                host.SetSpeed(1);
                Press("Craft gear"); // the mastered tool now changes duties
                Assert.AreEqual(1,w.GearPlan(picks,StaffGear.Pick));
                yield return new WaitForSecondsRealtime(.4f);
                Shot("left");
                Press("Join crew");
                yield return new WaitForSecondsRealtime(.5f);
                Assert.IsFalse(w.DispatchOnly);
                Assert.AreEqual(shift,w.StageRuns);
                Shot("joined");
                w.RequestStageEnd();
                host.SetSpeed(6);
                limit=Time.realtimeSinceStartup+35;
                while(w.StagePhase!=StagePhase.Hub && Time.realtimeSinceStartup<limit) yield return null;
                Assert.AreEqual(StagePhase.Hub,w.StagePhase);
                host.SetSpeed(1);
                yield return new WaitForSecondsRealtime(1.25f);
                Press("Open workshop");
                yield return new WaitForSecondsRealtime(.35f);
                Assert.IsNotNull(GameObject.Find("Equipment page"));
                yield return new WaitForSecondsRealtime(.22f);
                Press("Gear previous");
                Press("Gear Pick");
                Press("Craft gear");
                Assert.AreEqual(1,w.GearRank(pupil,StaffGear.Pick));
                Assert.AreEqual(18,w.GearNeed(pupil,StaffGear.Pick));
                yield return new WaitForSecondsRealtime(.4f);
                Shot("apprentice");
                EnsureCrewWorking(w);
                host.SetSpeed(4);
                limit=Time.realtimeSinceStartup+30;
                while (w.DispatchOnly && !w.CanMakeGear(pupil,StaffGear.Pick) && Time.realtimeSinceStartup<limit) yield return null;
                yield return new WaitForSecondsRealtime(.35f);
                Press("Craft gear");
                Assert.AreEqual(2,w.GearRank(pupil,StaffGear.Pick));
                Summary(w,"apprentice advanced");
                var save=SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0");
                Assert.IsNotNull(save);
                var loaded=new GameWorld(w.Defs,w.Seed,continuousMining:w.ContinuousMining);
                loaded.NewGame();
                SaveSystem.Apply(loaded,save);
                Assert.AreEqual(3,loaded.GearRank(loaded.Crew.Get(picks.Id),StaffGear.Pick));
                Assert.AreEqual(1,loaded.GearPlan(loaded.Crew.Get(picks.Id),StaffGear.Pick));
                Assert.AreEqual(2,loaded.GearRank(loaded.Crew.Get(pupil.Id),StaffGear.Pick));
                Assert.AreEqual(2,loaded.Crew.ActiveCarts);
                Assert.IsTrue(loaded.DispatchOnly && loaded.OilPipeInstalled);
                Assert.AreEqual(w.Wallet.BalanceCents,loaded.Wallet.BalanceCents);
                // Move from the new apprentice back to the mentor. Only two
                // actual, directed cuts can stamp their tool.
                Press("Gear next");
                Assert.AreEqual(1,w.GearPlan(picks,StaffGear.Pick));
                limit=Time.realtimeSinceStartup+48;
                while (w.DispatchOnly && w.GearMarks(picks,StaffGear.Pick)==0 &&
                       Time.realtimeSinceStartup<limit) yield return null;
                Assert.AreEqual(1,w.GearMarks(picks,StaffGear.Pick));
                Assert.AreEqual(1,w.GearFirstMark(picks,StaffGear.Pick));
                yield return new WaitForSecondsRealtime(.3f);
                Shot("first-mark");
                Press("Craft gear");
                Assert.AreEqual(2,w.GearPlan(picks,StaffGear.Pick));
                limit=Time.realtimeSinceStartup+48;
                while (w.DispatchOnly && w.GearMarks(picks,StaffGear.Pick)<2 &&
                       Time.realtimeSinceStartup<limit) yield return null;
                Assert.AreEqual(2,w.GearMarks(picks,StaffGear.Pick));
                host.SetSpeed(1);
                yield return new WaitForSecondsRealtime(.4f);
                Shot("engraved");
                Summary(w,"both directions engraved");
                var cash=w.Wallet.BalanceCents;
                Press("Gear roster");
                yield return new WaitForSecondsRealtime(.25f);
                Assert.IsNull(GameObject.Find("Gear ready 1 Pick"),"Max level has no upgrade");
                Assert.AreEqual(w.CanMakeGear(team[1],StaffGear.Survey),GameObject.Find("Gear ready 2 Survey")!=null);
                Shot("roster-upgraded");
                Press("Next upgrade");
                Assert.IsNotNull(GameObject.Find("Equipment page"));
                Assert.AreEqual(cash,w.Wallet.BalanceCents);
                yield return new WaitForSecondsRealtime(.3f);
                Shot("next");
                var state = SaveSystem.Capture(w,null);
                SaveSystem.Apply(loaded,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(state)));
                Assert.AreEqual(2,loaded.GearMarks(loaded.Crew.Get(picks.Id),StaffGear.Pick));
            }
            finally
            {
                DeviceSettings.ReduceMotion=oldMotion;
                Application.runInBackground=oldFocus;
                GameBootstrap.TestMode=previous;
            }
        }
    }
}
