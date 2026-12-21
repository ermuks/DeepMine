using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class MidgameDiscoveryPlayTests
    {
        private bool previousTest;
        private GameBootstrap host;

        [UnitySetUp]
        public IEnumerator OfficeWithoutTutorial()
        {
            previousTest=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i=0;i<24;i++) yield return null;
            host=GameBootstrap.Instance;
            Assert.AreNotEqual(Path.GetFullPath(SaveSystem.DefaultDirectory),Path.GetFullPath(GameBootstrap.ActiveSaveDir));
            Assert.IsFalse(host.AutosaveEnabled);
            host.CloseMainMenu();
            host.EndTutorial();
            host.SetLanguage(Language.Korean);
            if (host.IsPaused) host.TogglePause();
            float until=Time.realtimeSinceStartup+12;
            while ((!host.Hud.Front.StageHubOpen || host.Hud.Front.StageFading ||
                GameObject.Find("Bathhouse sign")==null) && Time.realtimeSinceStartup<until) yield return null;
            Assert.AreEqual(-1,host.TutorialStep);
            Assert.IsTrue(host.World.ContinuousMining && host.Hud.Front.StageHubOpen);
            Assert.IsFalse(host.Hud.Front.StageFading);
        }

        [TearDown]
        public void Restore()
        {
            if (host!=null && host.IsPaused) host.TogglePause();
            GameBootstrap.TestMode=previousTest;
        }

        private static string Read(string name)
        {
            Canvas.ForceUpdateCanvases();
            var target=GameObject.Find(name);
            Assert.IsNotNull(target,name);
            var line=target.GetComponent<Text>();
            Assert.IsFalse(line.raycastTarget,name);
            Assert.LessOrEqual(line.preferredWidth,line.rectTransform.rect.width+1,line.text);
            return line.text;
        }

        private static void Shot(string name)
        {
            string folder=GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,"discovery-"+name+".png"));
        }

        [UnityTest]
        public IEnumerator DoorShowsBankedXpIndependentlyOfNextRefill()
        {
            var w=host.World;
            const string sign="Bathhouse sign";
            Assert.AreEqual("목욕탕",Read(sign));
            w.AdvanceBathhouse(w.BathhouseSecondsLeft+1);
            yield return null;
            int xp=GameWorld.BathhouseXp(w.BathhouseLevel);
            Assert.AreEqual(xp,w.BathReserveXp);
            StringAssert.Contains(xp+" XP",Read(sign));
            Shot("bath");
            Assert.IsTrue(w.TakeBath(w.Crew.Workers[0],true,xp));
            yield return null;
            Assert.AreEqual("목욕탕",Read(sign));
            w.AdvanceBathhouse(GameWorld.BathhouseInterval(1)*4000);
            yield return null;
            StringAssert.Contains("100,000 XP",Read(sign));
        }

        [UnityTest]
        public IEnumerator BathPromptDistinguishesWaitingReadyAndCappedCrew()
        {
            var w=host.World;
            const string prompt="Bath forecast";
            void Open() => GameObject.Find("Open bathhouse").GetComponent<Button>().onClick.Invoke();
            Open();
            yield return null;
            StringAssert.Contains("충전되면",Read(prompt));
            Assert.IsTrue(host.Hud.Front.StageBack());
            w.AdvanceBathhouse(w.BathhouseSecondsLeft+1);
            Open();
            yield return null;
            StringAssert.Contains("지금 목욕",Read(prompt));
            Shot("bath-ready");
            Assert.IsTrue(host.Hud.Front.StageBack());
            w.AdvanceBathhouse(GameWorld.BathhouseInterval(1)*4000);
            foreach (var worker in w.Crew.Workers)
                Assert.IsTrue(w.TakeBath(worker,true,w.PreviewBathXp(worker,true)));
            Assert.Greater(w.BathReserveXp,0);
            Open();
            yield return null;
            StringAssert.Contains("인부가 없어요",Read(prompt));
        }

        [UnityTest]
        public IEnumerator BenchPointsToInventoryOnlyForUsableMissingParts()
        {
            var w=host.World;
            var front=host.Hud.Front;
            const int iron=SupplyCatalog.FoodCount, quartz=iron+4;
            const string status="Gear action status";
            Assert.IsTrue(w.AddSupply(0) && w.AddSupply(quartz));
            front.OpenWorkshop();
            yield return null;
            StringAssert.Contains("광물 입고 시 재료 획득",Read(status));
            Assert.IsTrue(w.AddSupply(iron,2));
            front.CloseWorkshop();
            front.OpenWorkshop();
            yield return new WaitForSecondsRealtime(.3f);
            StringAssert.Contains("보급 뽑기 → 보관함 → 강화 재료",Read(status));
            Assert.AreEqual(2,w.SupplyCount(iron));
            Assert.IsFalse(GameObject.Find("Craft gear").GetComponent<Button>().IsInteractable());
            Shot("gear");
            // The extra iron and quartz cannot satisfy the remaining copper cost.
            Assert.IsTrue(w.UseSupply(iron));
            front.CloseWorkshop();
            front.OpenWorkshop();
            yield return null;
            StringAssert.Contains("광물 입고 시 재료 획득",Read(status));
        }

        [UnityTest]
        public IEnumerator MapDistinguishesAnOpeningFromTheFirstLoadedCrossing()
        {
            var w=host.World;
            var front=host.Hud.Front;
            w.StartStage();
            yield return StagePlayWait.AfterDeparture(host);
            host.TogglePause();
            DebugWorldTools.Carve(w,4,-2.5,5.9,-1.7);
            DebugWorldTools.Carve(w,6.1,-2.5,8,-1.7);
            var worker=DebugWorldTools.SpawnWorker(w,5,-2.5);
            var soil=w.Defs.Materials.IdOf("Soil");
            void Walk(int steps)
            {
                for (int i=0;i<=steps;i++)
                {
                    worker.Motor.X=5.4+i*.05;
                    worker.Motor.Y=-2.5;
                    w.TickColony(1f/60);
                }
            }
            worker.Backpack.Add(soil,1,150);
            Walk(3);
            Assert.Greater(w.ColonyMeters,0);
            front.ToggleColonyMap();
            yield return null;
            const string details="Route details";
            StringAssert.Contains("지름길 첫 통과 0",Read("Haul status"));
            StringAssert.Contains("지름길",Read(details));
            StringAssert.Contains("마우스",Read(details));
            Shot("connect");
            front.CloseColonyMap();
            var cut=MiningShape.Make(MiningShapeType.Square,80,1,600,-210,1,0);
            w.Mining.Strike(cut,w.Player.Gate,w.Player.Backpack,new StrikeResult(w.Defs.Materials.Count),true,true);
            worker.Backpack.Clear();
            Walk(36);
            Assert.Greater(w.PassageOpenings,0);
            Assert.Zero(w.ExpressTrips);
            front.ToggleColonyMap();
            yield return null;
            StringAssert.Contains("짐 든 인부",Read(details));
            StringAssert.Contains("지름길 첫 통과 0",Read("Haul status"));
            Shot("opened");
            front.CloseColonyMap();
            worker.Backpack.Add(soil,1,150);
            Walk(36);
            Assert.Greater(w.ExpressTrips,0);
            front.ToggleColonyMap();
            yield return null;
            StringAssert.Contains("운반 시간",Read(details));
            StringAssert.Contains("지름길 첫 통과 1",Read("Haul status"));
            Assert.IsTrue(host.IsPaused);
            front.CloseColonyMap();
        }
    }
}
