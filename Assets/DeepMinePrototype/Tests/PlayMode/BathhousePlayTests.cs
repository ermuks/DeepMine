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
    public sealed class BathhousePlayTests
    {
        private bool previousTest,previousMotion,previousBackground,previousFixed;
        private int previousHz;
        private GameBootstrap host;

        [UnitySetUp]
        public IEnumerator LoadOffice()
        {
            previousTest=GameBootstrap.TestMode;
            previousMotion=DeviceSettings.ReduceMotion;
            previousBackground=Application.runInBackground;
            previousFixed=GameBootstrap.FixedStep;
            previousHz=GameBootstrap.FixedStepHz;
            GameBootstrap.TestMode=true;
            Application.runInBackground=true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for(int frame=0;frame<24;frame++) yield return null;
            host=GameBootstrap.Instance;
            Assert.IsNotNull(host);
            Assert.AreNotEqual(Path.GetFullPath(SaveSystem.DefaultDirectory),
                Path.GetFullPath(GameBootstrap.ActiveSaveDir));
            Assert.IsFalse(host.AutosaveEnabled);
            host.CloseMainMenu();
            if(host.IsPaused) host.TogglePause();
            host.SetSpeed(1);
            DeviceSettings.ReduceMotion=true;
            Assert.IsTrue(host.World.ContinuousMining);
            Assert.AreEqual(StagePhase.Hub,host.World.StagePhase);
            yield return WaitForOffice();
        }

        // ShowHub constructs the bathhouse halfway through FadeThrough, while
        // StageFade/Black still owns every hit. Wait for the real transition
        // to finish, then test the button with the ordinary raycast below.
        private static IEnumerator WaitForOffice()
        {
            var game=GameBootstrap.Instance;
            float until=Time.realtimeSinceStartup+12f;
            do
            {
                yield return null;
                var front=game.Hud.Front;
                if(!game.MenuOpen && game.World.StagePhase==StagePhase.Hub && front.StageHubOpen &&
                    !front.StageFading && !front.StagePageOpen && GameObject.Find("StageFade/Black")==null &&
                    GameObject.Find("Open bathhouse")!=null) yield break;
            } while(Time.realtimeSinceStartup<until);
            Assert.Fail($"Office unavailable. Menu={game.MenuOpen}, hub={game.Hud.Front.StageHubOpen}, "+
                $"fade={game.Hud.Front.StageFading}, page={game.Hud.Front.StagePageOpen}");
        }

        private static IEnumerator WaitForTitle()
        {
            float until=Time.realtimeSinceStartup+12f;
            do
            {
                yield return null;
                var menu=GameObject.Find("MainMenu");
                if(menu!=null && menu.GetComponent<CanvasGroup>().alpha>=.999f &&
                    !GameBootstrap.Instance.Hud.Front.StageFading && GameObject.Find("StageFade/Black")==null)
                    yield break;
            } while(Time.realtimeSinceStartup<until);
            Assert.Fail("Title did not finish opening");
        }

        [TearDown]
        public void RestoreSettings()
        {
            if(host!=null)
            {
                if(host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
            }
            GameBootstrap.FixedStep=previousFixed;
            GameBootstrap.FixedStepHz=previousHz;
            GameBootstrap.TestMode=previousTest;
            Application.runInBackground=previousBackground;
            DeviceSettings.ReduceMotion=previousMotion;
        }

        private static void Shot(string scene)
        {
            string dir=GameBootstrap.Arg("-dmLobbyFrames");
            if(string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            string path=Path.Combine(dir,"bath-"+scene+".png");
            ViewSize.Capture(path);
            if(ViewSize.Offscreen) Assert.Greater(new FileInfo(path).Length,0);
        }

        private static T Find<T>(string name) where T:Component
        {
            var go=GameObject.Find(name);
            Assert.IsNotNull(go,name);
            var component=go.GetComponent<T>();
            Assert.IsNotNull(component,name+" missing "+typeof(T).Name);
            return component;
        }

        private static void Press(string name)
        {
            Canvas.ForceUpdateCanvases();
            var button=Find<Button>(name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),name);
            var rect=(RectTransform)button.transform;
            var camera=ViewSize.Offscreen?GameBootstrap.Instance.CameraCtl.Cam:null;
            var pos=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center));
            Assert.That(pos.x,Is.InRange(0f,(float)ViewSize.Width),name);
            Assert.That(pos.y,Is.InRange(0f,(float)ViewSize.Height),name);
            var pointer=new PointerEventData(EventSystem.current){position=pos};
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,name);
            Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),
                name+" blocked by "+hits[0].gameObject.name);
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        }

        private static IEnumerator OpenBathhouse()
        {
            yield return WaitForOffice();
            Press("Open bathhouse");
            yield return new WaitForSecondsRealtime(.3f);
            Find<RectTransform>("Bathhouse");
            Assert.IsNotEmpty(Find<Text>("Bath progress").text);
            Assert.IsNotEmpty(Find<Text>("Bath level").text);
            Assert.IsNotEmpty(Find<Text>("Bath reserve").text);
            Assert.IsNotNull(Find<Image>("Bath scene").sprite);
        }

        private static void CheckReceipt()
        {
            var enter=GameObject.Find("Bath enter");
            if(enter!=null) Assert.IsFalse(enter.GetComponent<Button>().IsInteractable(),
                "A second click on the receipt must not spend more XP");
        }

        // Overflow labels may have disjoint layout rects while the glyphs overlap.
        // Compare the rendered geometry in the worker button's own coordinates.
        private static void CheckWorkerLabels(int slot=0)
        {
            Canvas.ForceUpdateCanvases();
            var row=Find<RectTransform>("Bath worker "+slot);
            var spans=new List<(Rect bounds,string label)>();
            foreach(var text in row.GetComponentsInChildren<Text>())
            {
                if(string.IsNullOrWhiteSpace(text.text)) continue;
                var mesh=text.canvasRenderer.GetMesh();
                Assert.IsNotNull(mesh,text.text);
                Assert.Greater(mesh.vertexCount,0,text.text);
                Vector2 min=Vector2.positiveInfinity,max=Vector2.negativeInfinity;
                foreach(var point in mesh.vertices)
                {
                    Vector2 local=row.InverseTransformPoint(text.transform.TransformPoint(point));
                    min=Vector2.Min(min,local);
                    max=Vector2.Max(max,local);
                }
                var box=Rect.MinMaxRect(min.x,min.y,max.x,max.y);
                Assert.GreaterOrEqual(box.xMin,row.rect.xMin,text.text);
                Assert.LessOrEqual(box.xMax,row.rect.xMax,text.text);
                foreach(var previous in spans)
                    Assert.IsFalse(previous.bounds.Overlaps(box),
                        $"{previous.label} {previous.bounds} overlaps {text.text} {box}");
                spans.Add((box,text.text));
            }
            Assert.AreEqual(4,spans.Count,"Name, serial, rank and XP must all remain visible");
        }

        private static void CheckScene(int level,bool warm=false)
        {
            var image=Find<Image>("Bath scene");
            Assert.IsNotNull(image.sprite);
            Assert.IsTrue(image.isActiveAndEnabled);
            StringAssert.StartsWith("Bath "+level+" ",image.sprite.name);
            if(warm) StringAssert.EndsWith(" 2",image.sprite.name);
            var corners=new Vector3[4];
            image.rectTransform.GetWorldCorners(corners);
            var camera=ViewSize.Offscreen?GameBootstrap.Instance.CameraCtl.Cam:null;
            foreach(var corner in corners)
            {
                var point=RectTransformUtility.WorldToScreenPoint(camera,corner);
                Assert.That(point.x,Is.InRange(0f,(float)ViewSize.Width),image.name);
                Assert.That(point.y,Is.InRange(0f,(float)ViewSize.Height),image.name);
            }
        }

        [UnityTest]
        public IEnumerator TitleLanguagesRebuildTheBathhouseWithoutSpendingXp()
        {
            var w=host.World;
            var data=SaveSystem.Capture(w,null);
            data.bathhouse.level=5;
            data.bathhouse.reserveXp=350;
            data.workers[0].stars=5;
            data.workers[0].starXp=9980;
            SaveSystem.Apply(w,data);
            foreach(var language in new[]{Language.English,Language.Japanese,Language.Korean})
            {
                host.OpenMainMenu();
                yield return WaitForTitle();
                bool en=language==Language.English,ja=language==Language.Japanese;
                string code=en?"en":ja?"ja":"ko";
                Press("MainMenu/Switchboard/Languages/"+(en?"English":ja?"日本語":"한국어"));
                yield return WaitForTitle();
                Assert.AreSame(w,host.World);
                Assert.AreEqual(language,w.Defs.Loc.Current);
                Press("MainMenu/Switchboard/Mine entrance/Continue");
                yield return OpenBathhouse();
                string title=en?"Golden cavern spring":ja?"地下黄金温泉":"지하 황금 온천";
                StringAssert.Contains(title,Find<Text>("Bath level").text);
                Press("Bath worker 0");
                yield return null;
                Assert.IsNotEmpty(Find<Text>("Bath selected").text);
                StringAssert.Contains("+20 XP",Find<Text>("Bath forecast").text);
                Shot("language-"+code);
                CheckWorkerLabels();
                var target=w.Crew.Workers[0];
                Assert.IsTrue(w.RenameStaff(target,en?"WWWWWWWWWWWWWWWW":
                    ja?"深鉱山現場安全管理監督作業員一二":"깊은광산현장안전관리감독인부일이"));
                Press("Bath worker 0");
                yield return null;
                CheckWorkerLabels();
                StringAssert.Contains("+20 XP",Find<Text>("Bath forecast").text);
                Shot("long-name-"+code);
                Press("Bath close");
                yield return WaitForOffice();
                Assert.AreEqual(350,w.BathReserveXp);
                Assert.AreEqual(9980,w.Crew.Workers[0].StarXp);
                SaveSystem.Apply(w,data);
            }
        }

        [UnityTest]
        public IEnumerator ActiveFramesCreditOnceAtBothSpeedsAndStopInTheMenu()
        {
            var w=host.World;
            var seed=SaveSystem.Capture(w,null);
            seed.bathhouse.level=5;
            seed.bathhouse.progress=0;
            SaveSystem.Apply(w,seed);
            GameBootstrap.FixedStep=true;
            GameBootstrap.FixedStepHz=60;
            host.TogglePause();
            double stopped=w.BathhouseSecondsLeft;
            for(int i=0;i<15;i++) yield return null;
            Assert.AreEqual(stopped,w.BathhouseSecondsLeft);
            host.TogglePause();
            host.OpenMainMenu();
            for(int i=0;i<15;i++) yield return null;
            Assert.AreEqual(stopped,w.BathhouseSecondsLeft);
            host.CloseMainMenu();
            host.SetSpeed(1);
            double t=w.Clock.SimTime;
            for(int i=0;i<30;i++) yield return null;
            double normal=w.Clock.SimTime-t;
            Assert.AreEqual(stopped-.5,w.BathhouseSecondsLeft,1e-6);
            Assert.Zero(w.BathReserveXp);
            host.SetSpeed(10);
            t=w.Clock.SimTime;
            for(int i=0;i<30;i++) yield return null;
            Assert.Greater(w.Clock.SimTime-t,normal*8,"The mine must actually be running faster");
            Assert.Zero(w.BathReserveXp);
            Assert.AreEqual(stopped-1,w.BathhouseSecondsLeft,1e-6);
            w.AdvanceBathhouse(w.BathhouseSecondsLeft-.005);
            Assert.Zero(w.BathReserveXp);
            yield return null;
            Assert.AreEqual(350,w.BathReserveXp);
            Assert.AreEqual(60d+.005-1d/60,w.BathhouseSecondsLeft,1e-6);
            Assert.Zero(w.Crew.Workers[0].StarXp);
        }

        [UnityTest]
        public IEnumerator EachConfirmedUpgradeChargesOnceAndShowsItsOwnSpring()
        {
            var w=host.World;
            Assert.AreEqual(1,w.BathhouseLevel);
            Shot("office");
            yield return OpenBathhouse();
            Assert.IsFalse(Find<Button>("Bath upgrade").IsInteractable());
            Assert.IsFalse(Find<Button>("Bath enter").IsInteractable());
            var bench=Find<Image>("Bathhouse bench");
            Assert.IsFalse(bench.raycastTarget);
            Assert.IsNotNull(bench.sprite);
            CheckScene(1);
            Shot("empty");
            Press("Bath close");
            yield return WaitForOffice();
            Assert.IsNull(GameObject.Find("Bathhouse"));

            // Use the ordinary upgrade buttons, with enough money to expose
            // accidental double payments even on the first confirmation.
            w.StageDeepCellY=-(long)GameWorld.BathhouseDepth(5)*WorldConstants.CellsPerMeter;
            w.Wallet.Earn(100_000_000_000L);
            w.AdvanceBathhouse(3*GameWorld.BathhouseInterval(1)+w.BathhouseSecondsLeft*.5);
            yield return OpenBathhouse();
            Press("Bath worker 0");
            yield return null;
            long reserve=w.BathReserveXp;
            Assert.AreEqual(75,reserve);
            CheckScene(1);
            Shot("level-1");
            for(int level=2;level<=5;level++)
            {
                long price=GameWorld.BathhouseCost(level);
                var spent=w.Wallet.LifetimeSpentCents;
                var wallet=w.Wallet.BalanceCents;
                double fraction=w.BathhouseSecondsLeft/GameWorld.BathhouseInterval(level-1);
                Press("Bath upgrade");
                Assert.AreEqual(level,w.BathhouseLevel);
                Assert.AreEqual(price,(long)(wallet-w.Wallet.BalanceCents));
                Assert.AreEqual(price,(long)(w.Wallet.LifetimeSpentCents-spent));
                Assert.AreEqual(fraction,w.BathhouseSecondsLeft/GameWorld.BathhouseInterval(level),1e-8);
                var saved=SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0");
                Assert.AreEqual(level,saved.bathhouse.level);
                Assert.AreEqual(reserve,saved.bathhouse.reserveXp);
                Assert.AreEqual(1-fraction,saved.bathhouse.progress,1e-6);
                yield return null;
                if(level==2) Shot("upgraded");
                Press("Bath upgraded");
                Assert.AreEqual(level,w.BathhouseLevel);
                Assert.AreEqual(price,(long)(w.Wallet.LifetimeSpentCents-spent));
                Assert.AreEqual(reserve,w.BathReserveXp);
                yield return new WaitForSecondsRealtime(.25f);
                CheckScene(level);
                Shot("level-"+level);
            }
            Assert.IsFalse(w.CanUpgradeBathhouse);
            Press("Bath close");
            yield return WaitForOffice();
            Assert.IsNull(GameObject.Find("Bathhouse"));
            Shot("office-final");
        }

        private static void PrepareRoster(GameWorld w)
        {
            for(int i=w.Crew.Count;i<10;i++) DebugWorldTools.SpawnWorker(w,6,0);
            var seed=SaveSystem.Capture(w,null);
            seed.bathhouse.level=5;
            seed.bathhouse.progress=.25;
            seed.bathhouse.reserveXp=1000;
            seed.workers[1].stars=5;
            seed.workers[1].starXp=9980;
            seed.workers[8].stars=1;
            seed.workers[8].starXp=250;
            seed.workshop.iron=seed.workshop.copper=100;
            SaveSystem.Apply(w,seed);
            w.Wallet.Earn(100_000);
            Assert.AreEqual(10,w.Crew.Count);
        }

        [UnityTest]
        public IEnumerator PreserveTheReserveAndSendTheSecondPageRecipientToReview()
        {
            var w=host.World;
            PrepareRoster(w);
            var senior=w.Crew.Workers[1];
            var recruit=w.Crew.Workers[8];
            yield return new WaitForSecondsRealtime(.45f);
            yield return OpenBathhouse();
            var spent=w.Wallet.LifetimeSpentCents;
            for(int i=0;i<8;i++) CheckWorkerLabels(i);
            Assert.IsNull(GameObject.Find("Bathhouse bench"));
            Press("Bath worker 1");
            yield return null;
            Assert.AreEqual(1000,w.BathReserveXp);
            Assert.AreEqual(9980,senior.StarXp);
            StringAssert.Contains("+20 XP",Find<Text>("Bath forecast").text);
            Shot("choice");
            DeviceSettings.ReduceMotion=false;
            Press("Bath enter");
            Assert.AreEqual(10000,senior.StarXp);
            Assert.AreEqual(980,w.BathReserveXp);
            Assert.AreEqual(250,recruit.StarXp);
            StringAssert.EndsWith(" 1",Find<Image>("Bath scene").sprite.name);
            yield return null;
            CheckReceipt();
            StringAssert.Contains("+20 XP",Find<Text>("Bath forecast").text);
            yield return new WaitForSecondsRealtime(1.3f);
            float deadline=Time.realtimeSinceStartup+6f;
            while(Time.realtimeSinceStartup<deadline &&
                !Find<Image>("Bath scene").sprite.name.EndsWith(" 2")) yield return null;
            CheckScene(5,true);
            Shot("warm");
            Press("Bath next");
            yield return null;
            CheckWorkerLabels(0);
            CheckWorkerLabels(1);
            Assert.IsFalse(Find<Image>("Bathhouse bench").raycastTarget);
            Assert.IsNull(GameObject.Find("Bath worker 2"));
            Press("Bath worker 0");
            yield return null;
            StringAssert.Contains("+50 XP",Find<Text>("Bath forecast").text);
            Press("Bath rank");
            yield return null;
            StringAssert.Contains("+750 XP",Find<Text>("Bath forecast").text);
            Assert.AreEqual(980,w.BathReserveXp);
            Assert.AreEqual(250,recruit.StarXp);
            Shot("second-page");
            Press("Bath enter");
            Assert.AreEqual(1,recruit.Stars);
            Assert.AreEqual(1000,recruit.StarXp);
            Assert.Zero(w.CarryXp(recruit));
            Assert.AreEqual(230,w.BathReserveXp);
            Assert.Zero(w.Crew.Workers[0].StarXp);
            Assert.AreEqual(spent,w.Wallet.LifetimeSpentCents);
            var saved=SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0");
            Assert.AreEqual(1000,saved.workers[8].starXp);
            Assert.AreEqual(230,saved.bathhouse.reserveXp);
            yield return null;
            CheckReceipt();
            StringAssert.Contains("+750 XP",Find<Text>("Bath forecast").text);
            Shot("ready");
            Press("Bath review");
            float until=Time.realtimeSinceStartup+10f;
            while(Time.realtimeSinceStartup<until && GameObject.Find("Staff promote")==null) yield return null;
            Assert.IsTrue(host.Hud.Front.StaffOpen);
            Assert.AreSame(recruit,host.Hud.Front.SelectedStaff);
            Assert.AreEqual(1,recruit.Stars);
            Assert.AreEqual(spent,w.Wallet.LifetimeSpentCents);
            Assert.AreEqual(100,w.GearStock(0));
            Assert.AreEqual(100,w.GearStock(1));
            yield return new WaitForSecondsRealtime(.35f);
            Shot("review");
            Press("Staff promote");
            Assert.AreEqual(2,recruit.Stars);
            Assert.Zero(recruit.StarXp);
            Assert.AreEqual(5000,(long)(w.Wallet.LifetimeSpentCents-spent));
            Assert.AreEqual(98,w.GearStock(0));
            Assert.AreEqual(99,w.GearStock(1));
            saved=SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0");
            Assert.AreEqual(2,saved.workers[8].stars);
            Assert.Zero(saved.workers[8].starXp);
            Assert.AreEqual(230,saved.bathhouse.reserveXp);
        }

        [UnityTest]
        public IEnumerator GradeOnlyThenWatchTheSameWorkerOnTheSecondPage()
        {
            var w=host.World;
            PrepareRoster(w);
            var target=w.Crew.Workers[8];
            yield return new WaitForSecondsRealtime(.45f);
            yield return OpenBathhouse();
            Press("Bath next");
            yield return null;
            Press("Bath previous");
            yield return null;
            Press("Bath next");
            yield return null;
            Press("Bath worker 0");
            yield return null;
            string serial="#"+target.Resume.serial.ToString("0000");
            StringAssert.Contains(serial,Find<Text>("Bath selected").text);
            Press("Bath close");
            yield return OpenBathhouse();
            StringAssert.Contains(serial,Find<Text>("Bath selected").text);
            Assert.IsNull(GameObject.Find("Bath worker 2"),"Remember the recipient's page too");
            Press("Bath rank");
            yield return null;
            Press("Bath grade");
            yield return null;
            StringAssert.Contains("+50 XP",Find<Text>("Bath forecast").text);
            Assert.IsNotEmpty(Find<Text>("Bath notice").text);
            var power=target.MaxStamina;
            Press("Bath enter");
            Assert.AreEqual(300,target.StarXp);
            Assert.AreEqual(950,w.BathReserveXp);
            Assert.Greater(target.MaxStamina,power);
            yield return null;
            CheckReceipt();
            yield return new WaitForSecondsRealtime(1.3f);
            CheckScene(5,true);
            Shot("before-watch");
            Press("Bath watch");
            float until=Time.realtimeSinceStartup+10f;
            while(Time.realtimeSinceStartup<until && (!w.DispatchRun || host.Hud.Front.StageFading ||
                host.Hud.Front.StageHubOpen || host.CameraCtl.ObservedWorker!=target)) yield return null;
            Assert.IsTrue(w.DispatchRun && w.DispatchOnly && w.Player.StageHidden);
            Assert.IsNull(GameObject.Find("Bathhouse"));
            Assert.AreSame(target,host.CameraCtl.ObservedWorker);
            Assert.AreEqual(target.Id,host.CameraCtl.TrackedAgentId);
            yield return new WaitForSecondsRealtime(.6f);
            Assert.AreSame(target,host.CameraCtl.ObservedWorker);
            Assert.AreEqual(target.Id,host.CameraCtl.TrackedAgentId);
            Assert.AreEqual(950,w.BathReserveXp);
            Shot("watch");
        }
    }
}
