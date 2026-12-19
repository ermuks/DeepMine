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
    internal static class ShiftButtonInput
    {
        internal static void Press(RectTransform rect)
        {
            Canvas.ForceUpdateCanvases();
            Assert.IsNotNull(rect);
            var button=rect.GetComponent<Button>();
            Assert.IsNotNull(button,rect.name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),rect.name);
            var camera=ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var pointer=new PointerEventData(EventSystem.current)
            {
                position=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center))
            };
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,rect.name);
            Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),
                rect.name+" blocked by "+hits[0].gameObject.name);
            ExecuteEvents.Execute(rect.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        }
    }

    public class ReturnPlayTests
    {
        private static void Snapshot(string name)
        {
            var folder=GameBootstrap.Arg("-dmLobbyFrames");
            if(!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,"return-"+name+".png"));
        }

        [UnityTest]
        public IEnumerator SellFromTheHudThenFinishInPlaceWithoutAnAbandonPrompt()
        {
            bool previous=GameBootstrap.TestMode;
            bool focus=Application.runInBackground;
            GameBootstrap.TestMode=true;
            Application.runInBackground=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                var w=host.World;
                host.CloseMainMenu();
                if(w.StagePhase==StagePhase.Hub) w.StartStage();
                if(host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
                yield return new WaitForSecondsRealtime(.9f);
                var p=w.Player;
                w.Nav.NodeOfFoot(8,0,out int nx,out int ny);
                p.Motor.Teleport(w.Nav,nx,ny);
                Assert.IsFalse(w.PlayerAtStageSalePoint);
                double x=p.Motor.X;
                var id=w.Defs.Materials.IdOf("Soil");
                var grams=w.Defs.Materials.Get(id).MassGrams;
                p.Backpack.Add(id,3,grams);
                Assert.IsFalse(p.Backpack.IsFull);
                var starting=w.Wallet.BalanceCents;
                var quote=w.UnsoldCents;
                int sales=0;
                w.Sold+=(who,r,post)=>sales++;
                yield return new WaitForSecondsRealtime(.25f);
                Assert.Zero(sales);
                Snapshot("partial");
                var sell=host.Hud.ProbeRect("sell");
                ShiftButtonInput.Press(sell);
                Assert.AreEqual(starting+quote,w.Wallet.BalanceCents);
                Assert.AreEqual(1,sales);
                Assert.IsTrue(p.Backpack.IsEmpty);
                Assert.IsFalse(p.ReadyToStrike(w));
                Assert.AreEqual(w.UnloadSeconds,p.StrikeLockUntil-w.Clock.SimTime,.001);
                float until=Time.realtimeSinceStartup+6;
                while(!p.ReadyToStrike(w) && Time.realtimeSinceStartup<until) yield return null;
                Assert.IsTrue(p.ReadyToStrike(w));
                Assert.AreEqual(x,p.Motor.X,.01);
                Assert.Zero(p.PendingCount);
                Assert.IsFalse(sell.GetComponent<Button>().IsInteractable());

                p.Backpack.Add(id,2,grams);
                var expected=starting+quote+w.UnsoldCents;
                var end=GameObject.Find("PostReturn");
                Assert.IsNotNull(end);
                double t=w.Clock.SimTime;
                ShiftButtonInput.Press(end.GetComponent<RectTransform>());
                until=Time.realtimeSinceStartup+6;
                while(w.StagePhase!=StagePhase.Hub && Time.realtimeSinceStartup<until) yield return null;
                Assert.AreEqual(StagePhase.Hub,w.StagePhase);
                Assert.Less(w.Clock.SimTime-t,.25,"Finishing an idle shift should not involve a walk");
                Assert.AreEqual(StageEnd.Returned,w.LastStageEnd);
                Assert.AreEqual(x,p.Motor.X,.01);
                Assert.IsFalse(host.Hud.Front.ConfirmOpen);
                Assert.IsFalse(w.ReturningToPost);
                Assert.IsNull(GameObject.Find("ReturningCargo"));
                Assert.IsNull(GameObject.Find("LeaveCargo"));
                while(host.Hud.Front.StageFading && Time.realtimeSinceStartup<until) yield return null;
                Assert.IsFalse(host.Hud.Front.StageFading);
                Assert.Zero(w.LoadedBags);
                Assert.AreEqual(2,sales);
                Assert.AreEqual(expected,w.Wallet.BalanceCents);
                Snapshot("settled");
            }
            finally { GameBootstrap.TestMode=previous; Application.runInBackground=focus; }
        }
    }
}
