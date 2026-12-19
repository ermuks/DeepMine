using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class PassagePlayTests
    {
        [UnityTest]
        public IEnumerator MapInspectionIsOptInAndNeverMovesTheCamera()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;i++) yield return null;
                var host = GameBootstrap.Instance;
                var w = host.World;
                var front = host.Hud.Front;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return new WaitForSecondsRealtime(.85f);
                host.TogglePause();
                front.ToggleColonyMap();
                yield return null;
                var button = front.ColonyChartRect.parent.Find("Colony_Passage").GetComponent<Button>();
                Assert.IsFalse(button.gameObject.activeInHierarchy);
                front.CloseColonyMap();

                DebugWorldTools.Carve(w, 4, -2.5, 5.9, -1.7);
                DebugWorldTools.Carve(w, 6.1, -2.5, 8, -1.7);
                var a = DebugWorldTools.SpawnWorker(w, 5, -2.5);
                var cut = MiningShape.Make(MiningShapeType.Square,80,1,600,-210,1,0);
                w.Mining.Strike(cut,w.Player.Gate,w.Player.Backpack,new StrikeResult(w.Defs.Materials.Count),true,true);
                a.Backpack.Add(w.Defs.Materials.IdOf("Soil"),1,150);
                for (int i=0; i<=24; i++)
                {
                    a.Motor.X=5.4+i*.05;
                    a.Motor.Y=-2.5;
                    w.TickColony(1f/60);
                }
                Assert.AreEqual(1, w.PassageCount);
                Assert.IsFalse(front.ColonyMapOpen);
                front.ToggleColonyMap();
                yield return new WaitForSecondsRealtime(.4f);
                Assert.IsTrue(button.isActiveAndEnabled);
                var before = w.Terrain.TotalCellsRemoved;
                var scale = host.CameraCtl.ZoomIndex;
                var x = host.CameraCtl.FocusX;
                var y = host.CameraCtl.FocusY;
                button.onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Assert.AreEqual(scale, host.CameraCtl.ZoomIndex);
                Assert.AreEqual(x, host.CameraCtl.FocusX, .01);
                Assert.AreEqual(y, host.CameraCtl.FocusY, .01);
                Assert.AreEqual(before, w.Terrain.TotalCellsRemoved);
                Assert.IsTrue(host.IsPaused);
                var title = button.GetComponentInChildren<Text>();
                Assert.LessOrEqual(title.preferredWidth, title.rectTransform.rect.width + 1, title.text);
                string folder = GameBootstrap.Arg("-dmLobbyFrames");
                if(!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,"passage-map.png"));
                front.CloseColonyMap();
                front.ToggleColonyMap();
                yield return null;
                Assert.IsTrue(button.isActiveAndEnabled);
                Assert.AreEqual(1,w.PassageCount);
                front.CloseColonyMap();
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = previous; }
        }
    }
}
