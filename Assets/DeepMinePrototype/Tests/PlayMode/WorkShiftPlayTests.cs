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
    public sealed class WorkShiftPlayTests
    {
        private bool wasTest, wasReduced, wasBackground;
        private GameBootstrap host;

        [UnitySetUp]
        public IEnumerator StartOffice()
        {
            wasTest=GameBootstrap.TestMode;
            wasReduced=DeviceSettings.ReduceMotion;
            wasBackground=Application.runInBackground;
            GameBootstrap.TestMode=true;
            Application.runInBackground=true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i=0;i<22;i++) yield return null;
            host=GameBootstrap.Instance;
            Assert.IsFalse(host.AutosaveEnabled);
            Assert.AreNotEqual(Path.GetFullPath(SaveSystem.DefaultDirectory),Path.GetFullPath(GameBootstrap.ActiveSaveDir));
            host.CloseMainMenu();
            if (host.IsPaused) host.TogglePause();
            host.SetSpeed(1);
            DeviceSettings.ReduceMotion=true;
            if (GameBootstrap.HasArg("-dmTimedShifts"))
                Assert.IsTrue(host.World.TimedShifts, "The scene must start the calendar through GameBootstrap.");
            else
                host.World.EnableTimedShifts();
            Assert.AreEqual(60, host.World.ShiftLength);
            yield return Until(()=>host.Hud.Front.StageHubOpen && !host.Hud.Front.StageFading &&
                !host.Hud.Front.StagePageOpen && GameObject.Find("Office exit")!=null, "office");
        }

        [TearDown]
        public void Restore()
        {
            GameBootstrap.TestMode=wasTest;
            DeviceSettings.ReduceMotion=wasReduced;
            Application.runInBackground=wasBackground;
        }

        private static IEnumerator Until(Func<bool> ready,string name)
        {
            float stop=Time.realtimeSinceStartup+22;
            do { yield return null; } while(!ready() && Time.realtimeSinceStartup<stop);
            Assert.IsTrue(ready(),name);
            yield return null;
            yield return null;
        }

        private void Press(string name)
        {
            Canvas.ForceUpdateCanvases();
            var go=GameObject.Find(name);
            Assert.IsNotNull(go,name);
            var button=go.GetComponent<Button>();
            Assert.IsNotNull(button,name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),name);
            var rect=(RectTransform)go.transform;
            var pos=RectTransformUtility.WorldToScreenPoint(ViewSize.Offscreen?host.CameraCtl.Cam:null,rect.TransformPoint(rect.rect.center));
            var pointer=new PointerEventData(EventSystem.current){position=pos};
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,name);
            Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),name+" blocked by "+hits[0].gameObject.name);
            ExecuteEvents.Execute(go,pointer,ExecuteEvents.pointerClickHandler);
        }

        private static void Shot(string name)
        {
            string dir=GameBootstrap.Arg("-dmLobbyFrames");
            if(string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            Canvas.ForceUpdateCanvases();
            ViewSize.Capture(Path.Combine(dir,name+".png"));
        }

        [UnityTest]
        public IEnumerator ReviewMultiplePagesAfterOfficeWork()
        {
            var w=host.World;
            // This fixture needs a second page. A regular new game starts solo.
            for(int i=w.Crew.Count;i<7;i++)
                w.Crew.Spawn(w.Recruitment.Generate(++w.Recruitment.Serial,0,0),0);
            Assert.IsTrue(w.BeginWorkShift());
            var leader=w.Crew.Workers[0];
            foreach(var miner in w.Crew.Workers)
                for(int i=0;i<3;i++)
                {
                    miner.Backpack.Add(1,100,w.Defs.Materials.Get(1).MassGrams);
                    w.SellBackpack(miner,w.StageSalePoint);
                }
            w.AdvanceShiftClock(60);
            yield return Until(()=>host.Hud.Front.ShiftReportOpen,"office summary");
            var stock=w.Market.Grams();
            Assert.AreEqual(7,w.ShiftLedger.workers.Length);
            Assert.AreEqual(1,w.ShiftLedger.workers[0].masteryAfter);
            var count=GameObject.Find("Shift growth count");
            Assert.IsNotNull(count);
            StringAssert.Contains("7", count.GetComponent<Text>().text);
            Shot("crew-page");
            Press("Next miners");
            yield return null;
            Assert.IsNotNull(GameObject.Find("Shift worker "+w.ShiftLedger.workers[6].serial));
            Shot("crew-last");
            Press("Previous miners");
            yield return null;
            Assert.IsNotNull(GameObject.Find("Shift worker "+leader.Resume.serial));
            Assert.IsTrue(host.Hud.Front.StageBack());
            yield return null;
            Assert.AreEqual(2,w.ShiftDay);
            Assert.AreEqual(stock,w.Market.Grams());
            Assert.AreEqual(0,w.Market.Trades);
        }

        [UnityTest]
        public IEnumerator FirstShiftCanStartAndCloseWithoutMoneyOrStaff()
        {
            var w=host.World;
            Assert.Zero(w.Wallet.BalanceCents.Sign);
            Assert.Zero(w.Crew.Count);
            Assert.IsFalse(w.StartDispatch());
            Assert.IsNull(GameObject.Find("Observe mine"));
            Shot("solo-office");
            Press("Office exit");
            yield return Until(()=>w.OnShift && w.StagePhase==StagePhase.Running &&
                !host.Hud.Front.StageFading, "solo departure");
            Assert.IsFalse(w.DispatchOnly);
            Assert.IsFalse(w.Player.StageHidden);
            Assert.IsNotNull(GameObject.Find("HaulReturn"));
            Assert.IsNull(GameObject.Find("HaulGive"));
            Shot("solo-field");
            w.AdvanceShiftClock(60);
            yield return Until(()=>host.Hud.Front.ShiftReportOpen && !host.Hud.Front.StageFading, "solo summary");
            Assert.Zero(w.ShiftLedger.workers.Length);
            Shot("solo-summary");
            Press("Shift to office");
            yield return Until(()=>!host.Hud.Front.ShiftReportOpen && w.ShiftDay==2, "next solo shift");
            Assert.AreEqual(120, w.ShiftLength);
            Assert.Zero(w.Crew.Count);
        }

        [UnityTest]
        public IEnumerator SendCrewCloseDayAndResume()
        {
            var w=host.World;
            // Arrange a staffed office using a paid draw, not an implicit starter.
            Assert.Zero(w.Crew.Count);
            var cost=w.DrawCost(0,10);
            w.Wallet.Earn(cost);
            Assert.IsTrue(w.TryDraw(0,10,cost,out _));
            Assert.Positive(w.Crew.Count);
            yield return Until(()=>GameObject.Find("Observe mine")!=null,"dispatch available after hiring");
            Assert.IsFalse(w.OnShift);
            double time=w.Clock.SimTime;
            for(int i=0;i<8;i++) yield return null;
            Assert.AreEqual(time,w.Clock.SimTime);
            Shot("office-start");
            Press("Observe mine");
            yield return Until(()=>w.OnShift && w.DispatchOnly && w.StagePhase==StagePhase.Running && !host.Hud.Front.StageFading,"dispatch");
            Assert.Greater(w.Clock.SimTime,time);
            Shot("working");
            // Run the same world while omitting idle rendering in this UI fixture.
            for(int frame=0;frame<3600 && w.ShiftRemaining>0.1;frame++)
            {
                w.Tick(1f/60);
                w.Market.Advance(1d/60);
                w.AdvanceBathhouse(1d/60);
                w.AdvanceShiftClock(1d/60);
            }
            yield return Until(()=>host.Hud.Front.ShiftReportOpen && !host.Hud.Front.StageFading,"first summary");
            Assert.IsTrue(w.ShiftPending);
            Assert.Greater(w.ShiftLedger.depositedGrams,0);
            Assert.AreEqual(w.Market.Grams(),w.ShiftLedger.depositedGrams);
            var closing=w.MarketQuote();
            time=w.Clock.SimTime;
            Shot("settlement");
            Press("Shift to office");
            yield return Until(()=>!host.Hud.Front.ShiftReportOpen && !host.Hud.Front.StagePageOpen,"office return");
            Assert.IsFalse(w.ShiftPending);
            Assert.AreEqual(2,w.ShiftDay);
            Assert.AreEqual(time,w.Clock.SimTime);
            Assert.AreEqual(closing,w.MarketQuote());
            Assert.AreEqual(0,w.Market.Trades);
            Shot("office-close");
            Press("Observe mine");
            yield return Until(()=>w.OnShift && w.ShiftRemaining<w.ShiftLength && !host.Hud.Front.StageFading,"next day");
            Assert.AreEqual(120,w.ShiftLength);
            Assert.Greater(w.Clock.SimTime,time);
            w.AdvanceShiftClock(w.ShiftLength);
            yield return Until(()=>host.Hud.Front.ShiftReportOpen && !host.Hud.Front.StageFading,"second summary");
            Press("Shift close");
            yield return null;
            Assert.IsFalse(w.ShiftPending);
            Assert.AreEqual(3,w.ShiftDay);
        }
    }
}
