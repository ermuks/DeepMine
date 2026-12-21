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
    public sealed class DrawPlayTests
    {
        private static string Folder => GameBootstrap.Arg("-dmLobbyFrames");
        private static void Shot(string name)
        {
            if (!string.IsNullOrEmpty(Folder)) ViewSize.Capture(Path.Combine(Folder,"draw-"+name+".png"));
        }
        private static void Press(string name)
        {
            var target = GameObject.Find(name);
            Assert.IsNotNull(target,name);
            Press(target.GetComponent<RectTransform>());
        }

        private static void Press(RectTransform rect)
        {
            Canvas.ForceUpdateCanvases();
            Assert.IsNotNull(rect);
            var button = rect.GetComponent<Button>();
            Assert.IsNotNull(button,rect.name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),rect.name);
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,rect.name);
            Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),
                rect.name+" blocked by "+hits[0].gameObject.name);
            ExecuteEvents.Execute(rect.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        }

        [Test]
        public void DrawContactsAreDistinctAndReleaseBeforeTheNextCard()
        {
            var signatures=new HashSet<int>();
            for(int i=0;i<4;i++)
            {
                var clip=MineAudio.DrawContact(i);
                Assert.IsNotNull(clip);
                try
                {
                    Assert.AreEqual(1,clip.channels);
                    Assert.Less(clip.length,.075f);
                    var samples=new float[clip.samples];
                    Assert.IsTrue(clip.GetData(samples,0));
                    Assert.AreEqual(0f,samples[0],.0001f);
                    Assert.AreEqual(0f,samples[samples.Length-1],.0001f);
                    float peak=0;
                    int signature=0;
                    foreach(float sample in samples)
                    {
                        peak=Mathf.Max(peak,Mathf.Abs(sample));
                        signature=unchecked(signature*31+Mathf.RoundToInt(sample*32767));
                    }
                    Assert.That(peak,Is.InRange(.1f,.601f));
                    Assert.IsTrue(signatures.Add(signature));
                }
                finally { UnityEngine.Object.DestroyImmediate(clip); }
            }
        }

        [UnityTest]
        public IEnumerator FirstOrderCanLeadStraightToWatchingTheNewHire()
        {
            bool oldTest=GameBootstrap.TestMode, oldMotion=DeviceSettings.ReduceMotion;
            try
            {
                GameBootstrap.TestMode=true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                if(host.IsPaused) host.TogglePause();
                DeviceSettings.ReduceMotion=true;
                var w=host.World;
                var front=host.Hud.Front;
                Assert.IsTrue(w.ContinuousMining);
                var oldCrew=new List<WorkerAgent>(w.Crew.Workers);
                w.Wallet.Earn(w.DrawCost(0,10));
                yield return new WaitForSecondsRealtime(1.5f);
                front.StageHubPress(2);
                yield return new WaitForSecondsRealtime(.45f);
                Shot("first-counter");
                Press("Draw ten");
                yield return new WaitForSecondsRealtime(.35f);
                Assert.IsTrue(front.DrawFinished);
                Assert.AreEqual(10,w.DrawCount);
                int lines=w.DrawHires;
                for(int i=0;i<SupplyCatalog.Count;i++)
                    if(w.SupplyCount(i)>0) ++lines;
                Assert.Greater(w.DrawHires,0);
                Assert.LessOrEqual(lines,4+w.DrawHires);
                Assert.IsNotNull(GameObject.Find("Draw card "+(lines-1)));
                Assert.IsNull(GameObject.Find("Draw card "+lines));
                Shot("first-delivery");
                Press("Watch new hire");
                yield return new WaitForSecondsRealtime(.65f);
                var rookie=host.CameraCtl.ObservedWorker;
                Assert.IsNotNull(rookie);
                Assert.IsFalse(oldCrew.Contains(rookie));
                Assert.IsTrue(w.DispatchRun && w.DispatchOnly && w.Player.StageHidden);
                Assert.AreEqual(rookie.Id,host.CameraCtl.TrackedAgentId);
                Shot("new-hire-at-work");
                host.CameraCtl.PanByPixels(new Vector2(50,0));
                Assert.IsNull(host.CameraCtl.ObservedWorker);
                Assert.IsTrue(w.DispatchOnly);
                host.CameraCtl.ObserveWorker(rookie);
                Assert.AreSame(rookie,host.CameraCtl.ObservedWorker);
                Press("Join field");
                yield return new WaitForSecondsRealtime(.45f);
                Assert.IsFalse(w.DispatchOnly || w.Player.StageHidden);
                Assert.IsNull(host.CameraCtl.ObservedWorker);
                Assert.AreEqual(10,w.DrawCount);
            }
            finally
            {
                DeviceSettings.ReduceMotion=oldMotion;
                GameBootstrap.TestMode=oldTest;
            }
        }

        [UnityTest]
        public IEnumerator DrawAndSpendAtTheBoard()
        {
            bool previous = GameBootstrap.TestMode;
            bool oldMotion = DeviceSettings.ReduceMotion;
            bool oldFocus = Application.runInBackground;
            MineAudio audio=null;
            var taps=new List<string>();
            void Track(string id,string clip)
            {
                if(id=="draw") taps.Add(clip);
            }
            try
            {
                GameBootstrap.TestMode=true;
                Application.runInBackground=true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                audio=host.GetComponentInChildren<MineAudio>();
                if(audio!=null) audio.Played+=Track;
                bool audible=audio!=null && DeviceSettings.MasterVolume>0 && DeviceSettings.EffectsVolume>0;
                host.CloseMainMenu();
                if(host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
                DeviceSettings.ReduceMotion=false;
                var w=host.World;
                var front=host.Hud.Front;
                w.RestoreStage(1,false,540,0,0);
                w.Wallet.Earn(5000000);
                yield return new WaitForSecondsRealtime(1.5f);
                front.StageHubPress(2);
                yield return new WaitForSecondsRealtime(.65f);
                Shot("counter");
                var ten=GameObject.Find("Draw ten").GetComponent<UiButtonFx>();
                var beforePreview=w.Wallet.BalanceCents;
                var afterTen=beforePreview-w.DrawCost(0,10);
                ten.Hover=true;
                yield return null;
                yield return null;
                StringAssert.Contains(UiFmt.Money(afterTen),
                    GameObject.Find("Draw budget").GetComponent<Text>().text);
                Assert.AreEqual(beforePreview,w.Wallet.BalanceCents);
                Assert.Zero(w.DrawCount);
                Shot("budget");
                ten.Hover=false;
                Press("Draw rates");
                yield return new WaitForSecondsRealtime(.26f);
                Assert.AreEqual("0.03%",GameObject.Find("Worker rate 5").GetComponent<Text>().text);
                Shot("rates");
                Press("Draw home");
                yield return new WaitForSecondsRealtime(.27f);
                var balance=w.Wallet.BalanceCents;
                int initialStaff=w.Crew.ActiveCount;
                long cost=w.DrawCost(0,10);
                Press("Draw ten");
                Assert.AreEqual(10,w.DrawCount);
                Assert.AreEqual(balance-cost,w.Wallet.BalanceCents);
                Assert.IsTrue(front.DrawShowing);
                Assert.Greater(w.DrawHires,0);
                Assert.AreEqual(initialStaff+w.DrawHires,w.Crew.ActiveCount);
                var save=SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0");
                Assert.AreEqual(10,save.draws.count);
                yield return new WaitForSecondsRealtime(.63f);
                Shot("open");
                float until=Time.realtimeSinceStartup+6;
                while(!front.DrawFinished && Time.realtimeSinceStartup<until) yield return null;
                Assert.IsTrue(front.DrawFinished);
                yield return new WaitForSecondsRealtime(.23f);
                Shot("ten");
                if(audible)
                {
                    Assert.That(taps.Count,Is.InRange(1,10));
                    for(int i=1;i<taps.Count;i++) Assert.AreNotEqual(taps[i-1],taps[i]);
                    Debug.Log("[DeepMine] Draw cards "+string.Join(",",taps));
                }
                else Assert.AreEqual(0,taps.Count);
                taps.Clear();
                Press("Draw card 0");
                yield return null;
                Press("Draw loot bag");
                yield return new WaitForSecondsRealtime(.3f);
                int mat=-1;
                for(int i=0;i<SupplyCatalog.Count;i++)
                    if(!SupplyCatalog.IsFood(i) && w.SupplyCount(i)>0) mat=i;
                // A small portion guarantees a separate step to the next grade.
                const int food=0;
                w.AddSupply(food,8);
                if(mat<0) w.AddSupply(mat=12);
                Press("Food supplies");
                yield return null;
                Press("Supply "+food);
                yield return null;
                var receiver=w.Crew.Workers.Find(a=>a.Stars<GameWorld.TopStars && w.FeedLimit(a,food)>0);
                if(receiver==null) receiver=DebugWorldTools.SpawnWorker(w,6,0);
                Press("Select recipient");
                yield return new WaitForSecondsRealtime(.22f);
                Shot("recipients");
                Press("Recipient "+receiver.Id);
                yield return new WaitForSecondsRealtime(.26f);
                int xp=receiver.StarXp;
                int n=w.SupplyCount(food);
                int bonus=w.PreviewFoodXp(receiver,food,1);
                Shot("food");
                Press("Use supply");
                yield return new WaitForSecondsRealtime(.24f);
                Assert.AreEqual(xp+bonus,receiver.StarXp);
                Assert.AreEqual(n-1,w.SupplyCount(food));
                StringAssert.Contains($"(+{bonus})",GameObject.Find("Food XP").GetComponent<Text>().text);
                Shot("food-earned");
                int needed=(GameWorld.XpPerGrade-w.GradeXp(receiver))/SupplyCatalog.FoodXp(food);
                Press("Supply grade");
                yield return new WaitForSecondsRealtime(.2f);
                Assert.AreEqual(n-1,w.SupplyCount(food),"Previewing a portion never spends it");
                StringAssert.Contains("→",GameObject.Find("Food XP").GetComponent<Text>().text);
                Shot("next-grade");
                Press("Use supply");
                yield return null;
                Assert.AreEqual(1,w.Grade(receiver));
                Assert.AreEqual(0,w.GradeXp(receiver));
                Assert.AreEqual(n-1-needed,w.SupplyCount(food));
                Assert.IsFalse(GameObject.Find("Use supply").GetComponent<Button>().IsInteractable(),
                    "A batch receipt cannot become a single-item purchase on double click");
                w.AddSupply(1,2);
                w.AddSupply(11,1);
                Press("Supply "+food);
                yield return null;
                int rare=w.SupplyCount(11);
                int priorXp=receiver.StarXp;
                var meal=w.PlanMeal(receiver,false);
                Press("Supply mix");
                yield return new WaitForSecondsRealtime(.22f);
                Assert.AreEqual(priorXp,receiver.StarXp);
                Shot("food-mix");
                Press("Supply grade");
                yield return new WaitForSecondsRealtime(.22f);
                Assert.AreEqual(priorXp,receiver.StarXp);
                Assert.AreEqual(rare,w.SupplyCount(11));
                Shot("food-mixed-max");
                Press("Supply grade");
                yield return null;
                Press("Use supply");
                yield return null;
                Assert.AreEqual(priorXp+meal.Gain,receiver.StarXp);
                Assert.AreEqual(rare,w.SupplyCount(11));
                Assert.IsFalse(GameObject.Find("Use supply").GetComponent<Button>().IsInteractable());
                // Keep the original recipient even when the office has not
                // seated a new hire yet. Reviewing never spends currency.
                if(receiver.StarXp<w.PromotionXp(receiver))
                {
                    w.AddSupply(0,w.PromotionXp(receiver)/SupplyCatalog.FoodXp(0));
                    Assert.IsTrue(w.FeedWorker(receiver,0,w.FeedLimit(receiver,0)));
                    Press("Supply 0");
                    yield return null;
                }
                var beforeReview=w.Wallet.BalanceCents;
                Press("Review recipient");
                yield return new WaitForSecondsRealtime(.48f);
                Assert.AreSame(receiver,front.SelectedStaff);
                Assert.IsNotNull(GameObject.Find("Promotion review"));
                Assert.AreEqual(beforeReview,w.Wallet.BalanceCents);
                Shot("review");
                Press("Review materials");
                yield return new WaitForSecondsRealtime(.28f);
                w.AddSupply(mat,1);
                Press("Supply "+mat);
                yield return new WaitForSecondsRealtime(.28f);
                Shot("materials");
                Press("Process all");
                Assert.AreEqual(0,w.SupplyCount(mat));
                yield return null;
                Press("Back to promotion");
                yield return new WaitForSecondsRealtime(.48f);
                Assert.AreSame(receiver,front.SelectedStaff);
                Assert.IsNotNull(GameObject.Find("Promotion review"));
                Assert.AreEqual(beforeReview,w.Wallet.BalanceCents);
                Press("Staff close");
                yield return new WaitForSecondsRealtime(.31f);
                // At one cent short the quote replaces the generic hint, but
                // crossing the exact boundary restores it without a modal.
                for(int id=12;id<=14;id++)
                {
                    Assert.IsTrue(w.AddSupply(id,64));
                    Assert.IsTrue(w.UseSupply(id,64));
                }
                long threshold=w.PromotionCost(receiver)+w.DrawCost(0,10)-1;
                if(w.Wallet.BalanceCents>threshold)
                    Assert.IsTrue(w.Wallet.TrySpend((long)w.Wallet.BalanceCents-threshold));
                else w.Wallet.Earn(threshold-w.Wallet.BalanceCents);
                Assert.IsTrue(w.CanPromote(receiver));
                front.StageHubPress(2);
                yield return new WaitForSecondsRealtime(.32f);
                ten=GameObject.Find("Draw ten").GetComponent<UiButtonFx>();
                ten.Hover=true;
                yield return null;
                yield return null;
                var budget=GameObject.Find("Draw budget").GetComponent<Text>();
                StringAssert.Contains("$0.01",budget.text);
                Assert.AreEqual(threshold,(long)w.Wallet.BalanceCents);
                Assert.AreEqual(10,w.DrawCount);
                Assert.IsTrue(ten.GetComponent<Button>().IsInteractable());
                Shot("promotion-budget");
                w.Wallet.Earn(1);
                yield return new WaitForSecondsRealtime(.38f);
                StringAssert.DoesNotContain("$0.01",budget.text);
                Assert.AreEqual(Theme.Bone,budget.color);
                ten.Hover=false;
                Press("Draw once");
                yield return null;
                int playedBeforeSkip=taps.Count;
                if(audible) Assert.Greater(playedBeforeSkip,0);
                Press("Draw skip");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsTrue(front.DrawFinished);
                Assert.AreEqual(playedBeforeSkip,taps.Count,"Draw taps after skip");
                Shot("one");
                Press("Draw done");
                yield return new WaitForSecondsRealtime(.29f);
                Assert.AreEqual(11,w.DrawCount);
                Press("Draw close");
                yield return new WaitForSecondsRealtime(.6f);
                w.RestoreStage(14,true,800,-100000,0,true);
                // Late-game lifetime hires affect offers even after retirement.
                w.Recruitment.HiredCount=22;
                w.Wallet.Earn(100000000000000L);
                yield return new WaitForSecondsRealtime(.7f);
                front.StageHubPress(2);
                yield return new WaitForSecondsRealtime(.6f);
                Assert.IsNull(GameObject.Find("Draw tier 7"));
                Assert.AreEqual(7,w.DrawBand);
                yield return new WaitForSecondsRealtime(.28f);
                Shot("deep-supply");
                DeviceSettings.ReduceMotion=true;
                Press("Draw ten");
                Assert.IsTrue(front.DrawFinished);
                Assert.AreEqual(21,w.DrawCount);
                yield return new WaitForSecondsRealtime(.31f);
                Shot("deep-supply-ten");
                Assert.AreEqual(playedBeforeSkip,taps.Count,"Reduced motion played the roll");
                Press("Draw done");
                yield return new WaitForSecondsRealtime(.27f);
                Assert.IsFalse(front.DrawShowing);
                Assert.AreEqual(21,SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0").draws.count);
                w.Recruitment.HiredCount=56;
                w.Wallet.Earn(long.MaxValue);
                Assert.IsNull(GameObject.Find("Draw tier 7"));
                Assert.AreEqual(7,w.DrawBand);
                yield return new WaitForSecondsRealtime(.24f);
                Shot("huge");
                foreach(string button in new[]{"Draw once","Draw ten"})
                {
                    var amount=GameObject.Find(button).GetComponentInChildren<Text>();
                    Assert.LessOrEqual(amount.preferredWidth,435,button);
                    Assert.LessOrEqual(amount.preferredHeight,76,button);
                }
            }
            finally
            {
                if(audio!=null) audio.Played-=Track;
                DeviceSettings.ReduceMotion=oldMotion;
                Application.runInBackground=oldFocus;
                GameBootstrap.TestMode=previous;
            }
        }
    }
}
