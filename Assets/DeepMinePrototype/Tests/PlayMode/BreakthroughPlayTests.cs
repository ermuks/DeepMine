using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class BreakthroughPlayTests
    {
        [UnityTest]
        public IEnumerator RevealMilestoneThenStartBoostedShift()
        {
            bool previous = GameBootstrap.TestMode, reduce = DeviceSettings.ReduceMotion;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0; i<24; ++i) yield return null;
                Assert.AreEqual(Path.Combine(Path.GetTempPath(), "deepmine_playmode_tests"), GameBootstrap.ActiveSaveDir);
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                DeviceSettings.ReduceMotion = false;
                w.RestoreStage(11,false,800,-69980,0);
                w.StageUnlocked = 11;
                // The carved chamber is disconnected from the surface sale point.
                w.StartStage();
                DebugWorldTools.Carve(w, 3,-699.9,13,-696);
                w.Nav.NodeOfFoot(8,-699.9,out int nx,out int ny);
                w.Player.Motor.Teleport(w.Nav,nx,ny);
                host.CameraCtl.ZoomIndex = 3;
                host.CameraCtl.LookAt(8,-699);
                yield return null;
                long y = w.StageFloorCellY;
                w.Terrain.BeginBatch();
                try { w.Terrain.SetCell(800,y,w.Defs.Materials.IdOf("Stone")); }
                finally { w.Terrain.EndBatch(); }
                var shape = MiningShape.Make(MiningShapeType.Square,1,1,800,y,0,-1);
                var receipt = w.Mining.Strike(shape,w.Player.Gate,w.Player.Backpack,new StrikeResult(w.Defs.Materials.Count));
                w.OnStrikeCompleted(w.Player,shape,receipt);
                Assert.IsTrue(w.StageCleared && w.NextStageUnlocked);
                yield return new WaitForSecondsRealtime(.23f);
                var tag = GameObject.Find("DeepRush");
                Assert.IsNotNull(tag);
                Assert.IsNotNull(GameObject.Find("DeepRushChips"));
                StringAssert.Contains("800",tag.GetComponentInChildren<Text>().text);
                Capture("rush-700");
                var expectedBalance = w.Wallet.BalanceCents + w.UnsoldCents;
                w.RequestStageEnd();
                yield return new WaitForSecondsRealtime(1.6f);
                Assert.AreEqual(StagePhase.Hub,w.StagePhase);
                Assert.AreEqual(expectedBalance,w.Wallet.BalanceCents);
                Assert.AreEqual(1,w.CartLoads);
                Assert.IsNull(host.Hud.Front.StageUnlockRect);
                Capture("rush-hub");
                DeviceSettings.ReduceMotion = true;
                var money = w.Wallet.BalanceCents;
                host.Hud.Front.StageHubPress(1);
                yield return StagePlayWait.AfterDeparture(host);
                Assert.AreEqual(12,w.StageNumber);
                Assert.AreEqual(1.5f,w.RushRate);
                Assert.AreEqual(money,w.Wallet.BalanceCents);
                Assert.IsNull(GameObject.Find("DeepRushChips"));
                Assert.IsNotNull(GameObject.Find("DeepRush"));
                Capture("rush-start");
            }
            finally
            {
                DeviceSettings.ReduceMotion = reduce;
                GameBootstrap.TestMode = previous;
            }
        }

        static void Capture(string name)
        {
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir,name + ".png"));
        }
    }
}
