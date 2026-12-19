using NUnit.Framework;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class BasinPlayTests
    {
        private static void Click(RectTransform target)
        {
            Assert.NotNull(target);
            var button=target.GetComponent<Button>();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),target.name);
            button.onClick.Invoke();
        }
        private static IEnumerator Shot(string label)
        {
            yield return new WaitForSecondsRealtime(.38f);
            string dir=GameBootstrap.Arg("-dmLobbyFrames");
            if(!string.IsNullOrEmpty(dir))ViewSize.Capture(Path.Combine(dir,label+".png"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator EstablishedMineGoesStraightFromHubToLiveCrew()
        {
            bool before = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var world = host.World;
                var front = host.Hud.Front;
                world.RestoreStage(6, false, 540, -10000, 0);
                for (int i = 0; i < 9; ++i) DebugWorldTools.SpawnWorker(world, 4 + i * .25, 0);
                yield return new WaitForSecondsRealtime(1.55f);
                yield return Shot("mine-hub");
                Assert.IsTrue(front.StageHubOpen);
                Assert.IsFalse(front.StagePageOpen || front.ColonyMapOpen);
                Assert.IsNull(GameObject.Find("Field progress"));
                foreach (Text label in GameObject.Find("StageHub").GetComponentsInChildren<Text>())
                {
                    StringAssert.DoesNotContain("분지", label.text);
                    StringAssert.DoesNotContain("Basins", label.text);
                    StringAssert.DoesNotContain("盆地", label.text);
                }
                var miner = world.Player;
                var beforeRun = world.StageRuns;
                Click(front.StageHubRect(1));
                yield return StagePlayWait.AfterDeparture(host);
                Assert.AreEqual(StagePhase.Running, world.StagePhase);
                Assert.AreEqual(beforeRun + 1, world.StageRuns);
                Assert.AreSame(miner, world.Player);
                Assert.IsNotNull(GameObject.Find("CrewOrders"));
                Assert.IsFalse(front.StageHubOpen || front.StagePageOpen || front.ColonyMapOpen);
                Assert.IsFalse(front.StageBack());
                var clock = world.Clock.SimTime;
                yield return Shot("mine-crew");
                Assert.Greater(world.Clock.SimTime, clock);
                Assert.IsFalse(host.IsPaused);
                host.TogglePause();
                var removed = world.Terrain.TotalCellsRemoved;
                yield return new WaitForSecondsRealtime(.18f);
                Assert.AreEqual(removed, world.Terrain.TotalCellsRemoved);
                Assert.IsNull(GameObject.Find("NestRoom"));
                Assert.IsNull(GameObject.Find("Colony roads"));
                Assert.IsNull(GameObject.Find("Branch controls"));
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = before; }
        }
    }
}
