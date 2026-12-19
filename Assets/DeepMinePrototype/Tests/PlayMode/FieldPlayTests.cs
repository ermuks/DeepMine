using NUnit.Framework;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class FieldPlayTests
    {
        private static void Click(RectTransform target)
        {
            Assert.NotNull(target);
            Button button=target.GetComponent<Button>();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),target.name);
            button.onClick.Invoke();
        }
        private static IEnumerator Shot(string label)
        {
            yield return new WaitForSecondsRealtime(.36f);
            string dir=GameBootstrap.Arg("-dmLobbyFrames");
            if(!string.IsNullOrEmpty(dir))ViewSize.Capture(Path.Combine(dir,label+".png"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator CrewWaitsForOrdersWithoutOpeningAnotherScreen()
        {
            bool before=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++)yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if(host.IsPaused)host.TogglePause();
                var w=host.World;
                var front=host.Hud.Front;
                w.RestoreStage(1,true,540,-300,0);
                for(int i=0;i<5;i++)DebugWorldTools.SpawnWorker(w,4+i*.25,0);
                yield return new WaitForSecondsRealtime(1.5f);
                Assert.IsTrue(front.StageHubOpen);
                Click(front.StageHubRect(1));
                yield return StagePlayWait.AfterDeparture(host);
                Assert.AreEqual(StagePhase.Running,w.StagePhase);
                Assert.IsNull(GameObject.Find("Branch controls"));
                Assert.IsNull(GameObject.Find("Side haul"));
                Assert.IsNull(GameObject.Find("Side work status"));
                Assert.IsNull(GameObject.Find("Colony roads"));
                Assert.AreEqual(CrewOrder.Down, w.CrewOrderNow);
                Click((RectTransform)GameObject.Find("CrewOrderOre").transform);
                Assert.AreEqual(CrewOrder.Ore, w.CrewOrderNow);
                Click((RectTransform)GameObject.Find("CrewOrderDown").transform);
                Assert.AreEqual(CrewOrder.Down, w.CrewOrderNow);
                yield return Shot("field-crew");
                Assert.IsFalse(front.StagePageOpen || front.ColonyMapOpen);
                Assert.IsFalse(host.IsPaused);
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
            }
            finally{GameBootstrap.TestMode=before;}
        }
    }
}
