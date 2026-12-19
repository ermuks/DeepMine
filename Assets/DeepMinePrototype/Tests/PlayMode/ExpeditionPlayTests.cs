using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    public class ExpeditionPlayTests
    {
        [UnityTest]
        public IEnumerator BothToolsWorkWithoutAPreShiftChoice()
        {
            bool previous = GameBootstrap.TestMode;
            bool focus = Application.runInBackground;
            GameBootstrap.TestMode = true;
            Application.runInBackground = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var front = host.Hud.Front;
                var world = host.World;
                world.RestoreStage(2, true, 540, -1000, 0);
                world.Upgrades.SetLevel("crew.recruit", 1);
                for (int i = 0; i < 8; i++) DebugWorldTools.SpawnWorker(world, 4 + i * .25, 0);
                world.Wallet.Earn(1_000_000);
                Assert.IsTrue(world.BuyTraining(PlayerTraining.Nodes(PlayerPage.Pickaxe)[0]));
                var pack = PlayerTraining.Nodes(PlayerPage.Backpack);
                Assert.IsTrue(world.BuyTraining(pack[0]));
                Assert.IsTrue(world.BuyTraining(pack[1]));
                float until = Time.realtimeSinceStartup + 8;
                while ((!front.StageHubOpen || front.StageFading) && Time.realtimeSinceStartup<until)
                    yield return null;
                Assert.IsTrue(front.StageHubOpen);
                Assert.IsFalse(front.StageFading);
                Assert.IsNull(GameObject.Find("Shift actions"),"No pre-shift kit panel");
                yield return new WaitForSecondsRealtime(.3f);
                Capture("expedition-office");
                front.StageHubPress(1);
                yield return StagePlayWait.AfterDeparture(host);
                Assert.AreEqual(3, world.StageNumber);
                Assert.AreEqual(32,world.WedgeDiameterCm);
                Assert.AreEqual(25,world.LanternSignalMeters);
                Assert.GreaterOrEqual(world.CrewCarrierCount, 2);
                Assert.IsNotNull(GameObject.Find("CrewOrders"));
                Assert.IsNotNull(front.ColonyButtonRect);
                Assert.IsNull(GameObject.Find("Branch controls"));
                Assert.IsNull(GameObject.Find("Side haul"));
                Capture("expedition-crew");
                Assert.IsTrue(world.SetCrewOrder(CrewOrder.Rally));
                yield return new WaitForSecondsRealtime(.3f);
                Capture("expedition-rally");
            }
            finally { GameBootstrap.TestMode = previous; Application.runInBackground = focus; }
        }

        static void Capture(string name)
        {
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir, name + ".png"));
        }
    }
}
