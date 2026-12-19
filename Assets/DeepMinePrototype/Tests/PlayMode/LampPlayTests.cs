using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class LampPlayTests
    {
        static IEnumerator Frame(string name,float wait)
        {
            yield return new WaitForSecondsRealtime(wait);
            yield return null;
            string dir=GameBootstrap.Arg("-dmLobbyFrames");
            if(!string.IsNullOrEmpty(dir))ViewSize.Capture(Path.Combine(dir,"lamp-"+name+".png"));
        }

        static void Click(RectTransform rect)
        {
            Assert.IsNotNull(rect);
            var button=rect.GetComponent<Button>();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),rect.name);
            button.onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator ComposeCancelReplaceSaveAndViewOnTitle()
        {
            bool prior=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;++i)yield return null;
                var game=GameBootstrap.Instance;
                var front=game.Hud.Front;
                var w=game.World;
                Assert.AreNotEqual(SaveSystem.DefaultDirectory,GameBootstrap.ActiveSaveDir);
                game.CloseMainMenu();
                if(game.IsPaused)game.TogglePause();
                w.RestoreStage(14,true,540,-100000,0);
                // Only dig the real terrain. This fixture gives the stamp two branches and a small central pillar.
                DebugWorldTools.Carve(w,5,-5.5,5.8,0);
                DebugWorldTools.Carve(w,3.4,-.8,7.4,-.48);
                DebugWorldTools.Carve(w,3.4,-2,3.88,-.48);
                DebugWorldTools.Carve(w,6.92,-2,7.4,-.48);
                DebugWorldTools.Carve(w,3.4,-2,7.4,-1.5);
                DebugWorldTools.Carve(w,-1,-5.5,12,-4.9);
                DebugWorldTools.Carve(w,11.5,-7,12,-4.9);
                yield return Frame("before",1.2f);
                Assert.IsNull(front.LampEntryRect);
                Click(front.OilInstallRect);
                if(!front.OilEndingFinished)Click(front.OilReplayRect);
                yield return Frame("ending",.25f);
                Assert.IsTrue(w.HasOilRecord && !w.HasLamp);
                Click(GameObject.Find("OilLamp").GetComponent<RectTransform>());
                Assert.IsTrue(front.LampOpen);
                yield return Frame("editor",.25f);
                Assert.IsTrue(front.StageBack());
                Assert.IsFalse(front.LampOpen || w.HasLamp);
                yield return Frame("hub",.25f);
                Click(front.LampEntryRect);
                yield return null;
                Assert.IsNotNull(front.LampChartRect);
                var balance=w.Wallet.BalanceCents;
                Click(front.LampApplyRect);
                Assert.IsFalse(front.LampOpen);
                Assert.IsTrue(w.HasLamp);
                var applied=w.CaptureMineLamp();
                var saved=SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0");
                Assert.AreEqual(applied.stencil,saved.mineLamp.stencil);
                yield return null;
                game.OpenMainMenu();
                yield return Frame("title",.65f);
                Assert.IsNotNull(GameObject.Find("My mine lantern"));
                game.CloseMainMenu();
                yield return new WaitForSecondsRealtime(.3f);
                Click(front.LampEntryRect);
                var chart=front.LampChartRect;
                var at=RectTransformUtility.WorldToScreenPoint(null,chart.TransformPoint(chart.rect.center));
                var evt=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                    {position=at,scrollDelta=Vector2.down};
                UnityEngine.EventSystems.ExecuteEvents.Execute(chart.gameObject,evt,UnityEngine.EventSystems.ExecuteEvents.scrollHandler);
                yield return Frame("replace",.25f);
                Click(front.LampApplyRect);
                Assert.AreNotEqual(applied.stencil,w.CaptureMineLamp().stencil);
                Assert.AreEqual(balance,w.Wallet.BalanceCents);
            }
            finally{GameBootstrap.TestMode=prior;}
        }
    }
}
