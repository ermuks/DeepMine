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
    public sealed class StarPlayTests
    {
        private static string Folder => GameBootstrap.Arg("-dmLobbyFrames");
        private static void Shot(string name)
        {
            if (!string.IsNullOrEmpty(Folder)) ViewSize.Capture(Path.Combine(Folder,"stars-"+name+".png"));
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
        public void FiveRanksHaveDistinctPortraitsAndHelmetTrimOnBothSides()
        {
            var sets=new HashSet<int>();
            var front=new HashSet<Sprite>();
            var back=new HashSet<Sprite>();
            using var atlas=new MinerPartAtlas();
            for(int i=1;i<=5;i++)
            {
                var art=MinerPortrait.Raster(1,i);
                int hash=873;
                foreach(var pixel in art) hash=unchecked(hash*31+pixel.GetHashCode());
                Assert.IsTrue(sets.Add(hash),"same standing portrait "+i);
                Assert.IsTrue(front.Add(atlas.RankedPart(1,i,RigJoint.Helmet,false)));
                Assert.IsTrue(back.Add(atlas.RankedPart(1,i,RigJoint.Helmet,true)));
            }
            Assert.AreSame(atlas.Front(1,RigJoint.Helmet),atlas.RankedPart(1,1,RigJoint.Helmet,false));
        }

        [Test]
        public void RanksHaveDistinctSilhouettesAndKeepWorkerColours()
        {
            using var atlas=new MinerPartAtlas(office:true);
            var helmets=new HashSet<string>();
            var collars=new HashSet<string>();
            for(int rank=1;rank<=5;rank++)
            {
                var suits=new HashSet<string>();
                for(int variant=0;variant<7;variant++)
                {
                    var art=MinerPortrait.Raster(variant,rank);
                    string Pixels(int y,int rows,bool outline=false)
                    {
                        var key=new System.Text.StringBuilder();
                        for(int i=y*MinerDots.Width;i<(y+rows)*MinerDots.Width;i++)
                        {
                            var p=art[i];
                            if(!outline) key.Append((char)p.r).Append((char)p.g).Append((char)p.b);
                            key.Append((char)p.a);
                        }
                        return key.ToString();
                    }
                    Assert.IsTrue(suits.Add(Pixels(3,6)),"Lost workwear identity at rank "+rank);
                    foreach(bool back in new[]{false,true})
                    {
                        var torso=atlas.RankedPart(variant,rank,RigJoint.Torso,back);
                        Assert.IsNotNull(torso);
                        Assert.AreSame(atlas.Front(variant,RigJoint.Head).texture,torso.texture);
                        if(rank>1) Assert.AreNotSame(atlas.Front(variant,RigJoint.Torso),torso);
                    }
                    if(variant!=1) continue;
                    string alpha=Pixels(15,MinerDots.Height-15,true);
                    Assert.IsTrue(helmets.Add(alpha),"Identical outlines at rank "+rank);
                    Assert.IsTrue(collars.Add(Pixels(6,4)),"Identical collars at rank "+rank);
                }
            }
        }

        [UnityTest]
        public IEnumerator CrewAndManagerAcrossZoomLevels()
        {
            bool before=GameBootstrap.TestMode, oldMotion=DeviceSettings.ReduceMotion;
            bool oldFocus=Application.runInBackground;
            GameBootstrap host=null;
            try
            {
                GameBootstrap.TestMode=true;
                Application.runInBackground=true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if(host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
                DeviceSettings.ReduceMotion=true;
                var w=host.World;
                w.RestoreStage(1,false,540,0,0);
                w.Upgrades.SetLevel("crew.recruit",1);
                for(int i=0;i<8;i++) DebugWorldTools.SpawnWorker(w,6,0);
                var seed=SaveSystem.Capture(w,null);
                for(int i=0;i<seed.workers.Count;i++) seed.workers[i].stars=1+i%5;
                SaveSystem.Apply(w,seed);
                yield return new WaitForSecondsRealtime(1.4f);
                Shot("team-office");
                w.SkipCommute=true;
                w.StartStage();
                yield return new WaitForSecondsRealtime(1.6f);
                Assert.AreEqual(StagePhase.Running,w.StagePhase);
                if(!host.IsPaused) host.TogglePause();
                // A stationary crowd on level ground isolates screen scale from
                // different paths, speeds, turns and random ore distribution.
                double[] offset={-3.4,-2.3,-1.25,-.62,.75,1.7,2.8,3.9};
                void Place(Agent a,double dx)
                {
                    w.Nav.NodeOfFoot(12+dx,0,out int nx,out int ny);
                    a.Motor.Teleport(w.Nav,nx,ny);
                }
                Place(w.Player,0);
                for(int i=0;i<offset.Length;i++) Place(w.Crew.Workers[i],offset[i]);
                var cam=host.CameraCtl;
                cam.LookAt(w.Player.Motor.X,.65);
                for(int z=0;z<cam.ZoomPixelsPerCell.Length;z++)
                {
                    cam.ZoomIndex=z;
                    for(int i=0;i<5;i++) yield return null;
                    Assert.AreEqual(cam.ZoomPixelsPerCell[z],cam.ShownPixelsPerCell,.0001f);
                    Assert.IsTrue(host.Characters.TryGetRig(w.Player.Id,out var feet,out _,out _));
                    var rigs=host.Characters.GetComponentsInChildren<CharacterVisualRig>();
                    Assert.GreaterOrEqual(rigs.Length,2);
                    int leaders=0;
                    foreach(var rig in rigs)
                    {
                        bool leader=(rig.transform.position-feet).sqrMagnitude<.0001f;
                        if(leader) leaders++;
                        float expected=w.Defs.Balance.VisualScale*(leader?1f:.8f);
                        Assert.AreEqual(expected,rig.transform.localScale.x,.0001f);
                        Assert.AreEqual(expected,rig.transform.localScale.y,.0001f);
                        if(!leader)
                        {
                            double dot=cam.ShownPixelsPerCell*expected/(MinerPartAtlas.Ppu*WorldConstants.CellSize);
                            Assert.GreaterOrEqual(dot,.999);
                            Assert.AreEqual(Math.Round(dot),dot,.001,"Non-integer worker dot at zoom "+z);
                        }
                    }
                    Assert.AreEqual(1,leaders);
                    Shot("team-z"+z);
                }
                cam.ZoomIndex=4;
                host.TogglePause();
                host.SetSpeed(10);
                DeviceSettings.ReduceMotion=false;
                double start=w.Clock.SimTime;
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.Greater(w.Clock.SimTime,start);
                Shot("team-shift");
            }
            finally
            {
                if(host!=null)
                {
                    if(host.IsPaused) host.TogglePause();
                    host.SetSpeed(1);
                }
                Application.runInBackground=oldFocus;
                DeviceSettings.ReduceMotion=oldMotion;
                GameBootstrap.TestMode=before;
            }
        }

        [UnityTest]
        public IEnumerator FoodPromotionAndFullCrewShift()
        {
            bool previous = GameBootstrap.TestMode;
            bool oldMotion = DeviceSettings.ReduceMotion;
            bool oldFocus = Application.runInBackground;
            try
            {
                GameBootstrap.TestMode=true;
                Application.runInBackground=true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if(host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
                DeviceSettings.ReduceMotion=false;
                var w=host.World;
                var front=host.Hud.Front;
                w.RestoreStage(1,false,540,0,0);
                w.Wallet.Earn(500000000);
                w.Upgrades.SetLevel("crew.recruit",1);
                for(int i=0;i<7;i++) DebugWorldTools.SpawnWorker(w,6,0);
                // Leave a gap in the legacy inventory to check that the grid closes it.
                for(int i=0;i<SupplyCatalog.FoodCount;i++)
                    if(i!=2) w.AddSupply(i,12);
                w.AddSupply(0,32); // One grade of bread left after the first promotion.
                var seed=SaveSystem.Capture(w,null);
                seed.workshop.iron=seed.workshop.copper=seed.workshop.crystal=1000;
                for(int i=0;i<seed.workers.Count;i++)
                {
                    seed.workers[i].stars=1+i%5;
                    seed.workers[i].starXp=i==3?4999:i==4?9899:0;
                }
                // Different outcomes on the same page, in the original hire order.
                seed.workers[5].starXp=1000;
                seed.workers[6].stars=4;
                seed.workers[6].starXp=5000;
                SaveSystem.Apply(w,seed);
                yield return new WaitForSecondsRealtime(1.7f);
                var actors=GameObject.Find("At the desk").GetComponent<OfficeActors>();
                var room=GameObject.Find("Office room").GetComponent<RectTransform>();
                float view=((RectTransform)room.parent).rect.width/room.localScale.x;
                float left=actors.FeetAt(0).x-view*.5f;
                room.GetComponent<OfficePan>().Frame((left+actors.FloorWidth-1920)/(actors.FloorWidth-view));
                yield return null;
                yield return null;
                Shot("office");
                Press("Office worker 1");
                yield return new WaitForSecondsRealtime(.76f);
                Assert.IsTrue(front.StaffOpen);
                var worker=w.Crew.Workers[0];
                Assert.AreSame(worker,front.SelectedStaff);
                Assert.AreEqual(0,w.Grade(worker));
                StringAssert.Contains("10",GameObject.Find("Staff grade").GetComponent<Text>().text);
                StringAssert.Contains("0 / 100 XP",GameObject.Find("Staff xp").GetComponent<Text>().text);
                StringAssert.Contains("→",GameObject.Find("Staff grade effect").GetComponent<Text>().text);
                Shot("profile");
                Press("Staff roster");
                yield return new WaitForSecondsRealtime(.28f);
                Text Status(int index) => GameObject.Find("Roster growth "+w.Crew.Workers[index].Id).GetComponent<Text>();
                Assert.AreEqual("+1",Status(0).text);
                Assert.IsNotNull(GameObject.Find("Meal key"));
                Assert.IsNotNull(Status(0).transform.parent.Find("Meal preview").GetComponent<Image>().sprite);
                Assert.AreEqual(44,w.SupplyCount(0),"Roster previews must not reserve or spend ingredients.");
                Assert.IsTrue(w.CanPromote(w.Crew.Workers[5]));
                Assert.AreEqual(UiKit.ActionGain,Status(5).color);
                Assert.IsFalse(w.CanPromote(w.Crew.Workers[6]));
                long gap=(w.PromotionCost(w.Crew.Workers[6])-(long)w.Wallet.BalanceCents);
                StringAssert.Contains(UiFmt.Money(gap),Status(6).text);
                Shot("roster");
                Press("Staff entry 1");
                yield return new WaitForSecondsRealtime(.27f);
                Press("Staff food");
                yield return new WaitForSecondsRealtime(.2f);
                Press("Staff food 0");
                yield return null;
                int bread=w.SupplyCount(0);
                int oneGrade=GameWorld.XpPerGrade/SupplyCatalog.FoodXp(0);
                var expectedMining=w.GradeValue(worker,StaffStat.Mining,1);
                var expectedStamina=w.GradeValue(worker,StaffStat.Stamina,1);
                Press("Staff food grade");
                yield return new WaitForSecondsRealtime(.25f);
                Assert.AreEqual("×"+oneGrade,GameObject.Find("Staff food count").GetComponent<Text>().text);
                StringAssert.Contains("→",GameObject.Find("Staff food notice").GetComponent<Text>().text);
                var choice=GameObject.Find("Staff food 1");
                var empty=GameObject.Find("Staff food 2");
                Assert.IsTrue(choice.GetComponent<Button>().interactable);
                Assert.AreEqual(Color.white,choice.GetComponentInChildren<UiIcon>().color);
                Assert.Zero(w.SupplyCount(2));
                Assert.IsNull(empty,"An absent food must not leave a disabled placeholder.");
                Assert.AreEqual(choice.transform.position.y,GameObject.Find("Staff food 3").transform.position.y,
                    "The third owned item should move into the gap.");
                Shot("meal");
                Press("Staff food mix");
                yield return null;
                Assert.IsNull(GameObject.Find("Staff food more"));
                Assert.AreEqual(bread,w.SupplyCount(0));
                Press("Staff food max");
                yield return new WaitForSecondsRealtime(.22f);
                Shot("mix-preview");
                Assert.Zero(worker.StarXp);
                Press("Staff food mix");
                yield return null;
                Assert.AreEqual("×"+oneGrade,GameObject.Find("Staff food count").GetComponent<Text>().text);
                Press("Staff feed");
                Assert.AreEqual(GameWorld.XpPerGrade,worker.StarXp);
                Assert.AreEqual(1,w.Grade(worker));
                Assert.AreEqual(0,w.GradeXp(worker));
                Assert.AreEqual(expectedMining,w.StaffValue(worker,StaffStat.Mining),.0001);
                Assert.AreEqual(expectedStamina,w.StaffValue(worker,StaffStat.Stamina),.0001);
                Assert.AreEqual(bread-oneGrade,w.SupplyCount(0));
                Assert.AreEqual(0,w.Crew.Workers[1].StarXp);
                Assert.AreEqual(GameWorld.XpPerGrade,SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0").workers[0].starXp);
                Assert.IsFalse(w.CanPromote(worker));
                yield return new WaitForSecondsRealtime(.27f);
                Shot("earned");
                Press("Staff food 0");
                yield return null;
                Press("Staff food max");
                yield return new WaitForSecondsRealtime(.23f);
                Shot("bulk");
                Press("Staff feed");
                Assert.AreEqual(10,w.Grade(worker));
                Assert.IsTrue(w.CanPromote(worker));
                int breadLeft=bread-w.PromotionXp(worker)/SupplyCatalog.FoodXp(0);
                Assert.AreEqual(breadLeft,w.SupplyCount(0));
                yield return new WaitForSecondsRealtime(.27f);
                Press("Staff promotion");
                yield return new WaitForSecondsRealtime(.29f);
                Shot("offer");
                long cost=w.PromotionCost(worker);
                var wallet=w.Wallet.BalanceCents;
                var speed=worker.MineRate;
                var afterPromotion=w.PromotedValue(worker,StaffStat.Mining);
                Press("Staff promote");
                yield return new WaitForSecondsRealtime(.38f);
                Assert.AreEqual(2,worker.Stars);
                Assert.AreEqual(0,worker.StarXp);
                Assert.Greater(worker.MineRate,speed);
                Assert.AreEqual(afterPromotion,w.StaffValue(worker,StaffStat.Mining),.0001);
                Assert.AreEqual(0,w.Grade(worker));
                Assert.AreEqual(20,w.GradeCap(worker));
                Assert.AreEqual(wallet-cost,w.Wallet.BalanceCents);
                Assert.AreEqual(2,SaveSystem.Read(GameBootstrap.ActiveSaveDir,"slot0").workers[0].stars);
                Shot("promoted");
                Press("Staff promotion done");
                yield return new WaitForSecondsRealtime(.25f);
                Press("Staff food");
                yield return null;
                Press("Staff food mix");
                yield return null;
                Press("Staff feed");
                yield return null;
                breadLeft-=oneGrade;
                Assert.Zero(w.SupplyCount(0));
                Assert.IsFalse(GameObject.Find("Staff feed").GetComponent<Button>().IsInteractable());
                Press("Staff food mix");
                yield return null;
                Assert.AreEqual("–",GameObject.Find("Staff food count").GetComponent<Text>().text);
                Assert.IsNull(GameObject.Find("Staff food 0"),"Empty stacks must disappear after feeding.");
                Assert.IsFalse(GameObject.Find("Staff feed").GetComponent<Button>().IsInteractable());
                Press("Staff food 1");
                yield return null;
                Assert.IsTrue(GameObject.Find("Staff feed").GetComponent<Button>().IsInteractable());
                Assert.AreEqual(12,w.SupplyCount(1));
                Press("Staff food back");
                yield return null;
                Press("Staff roster");
                yield return new WaitForSecondsRealtime(.23f);
                Press("Staff entry 4");
                yield return new WaitForSecondsRealtime(.29f);
                Press("Staff food");
                yield return null;
                Press("Staff food 11");
                yield return null;
                var quote=GameObject.Find("Staff promotion quote").GetComponent<Text>();
                StringAssert.Contains("$50M",quote.text);
                Assert.LessOrEqual(quote.preferredWidth,quote.rectTransform.rect.width);
                Press("Staff feed");
                yield return new WaitForSecondsRealtime(.24f);
                Shot("carry");
                Assert.AreEqual(11,w.SupplyCount(11));
                Assert.AreEqual(4999+SupplyCatalog.FoodXp(11),w.Crew.Workers[3].StarXp);
                Assert.AreEqual(SupplyCatalog.FoodXp(11)-1,w.CarryXp(w.Crew.Workers[3]));
                yield return null;
                Press("Staff promotion");
                yield return new WaitForSecondsRealtime(.3f);
                var offer=GameObject.Find("Staff promote").GetComponent<Button>();
                Assert.IsFalse(offer.IsInteractable());
                var shortfall=GameObject.Find("Staff promotion balance").GetComponent<Text>();
                long missing=(w.PromotionCost(w.Crew.Workers[3])-(long)w.Wallet.BalanceCents);
                StringAssert.Contains(UiFmt.Money(missing),shortfall.text);
                Shot("fee");
                Assert.IsTrue(front.StageBack());
                yield return null;
                Press("Staff roster");
                yield return new WaitForSecondsRealtime(.25f);
                Press("Staff entry 5");
                yield return new WaitForSecondsRealtime(.25f);
                var director=w.Crew.Workers[4];
                Assert.AreEqual(5,director.Stars);
                Assert.AreEqual(98,w.Grade(director));
                var original=director.MineRate;
                Press("Staff food");
                yield return new WaitForSecondsRealtime(.22f);
                Press("Staff food 11");
                yield return null;
                Press("Staff feed");
                yield return new WaitForSecondsRealtime(.23f);
                Shot("overflow");
                Assert.AreEqual(11,w.SupplyCount(11));
                Assert.AreEqual(9899,director.StarXp);
                StringAssert.Contains((SupplyCatalog.FoodXp(11)-101).ToString(),
                    GameObject.Find("Staff food notice").GetComponent<Text>().text);
                Press("Staff feed confirm");
                Assert.AreEqual(10,w.SupplyCount(11));
                Assert.AreEqual(10000,director.StarXp);
                Assert.AreEqual(100,w.Grade(director));
                Assert.Greater(director.MineRate,original);
                Assert.IsFalse(w.CanPromote(director));
                Assert.Zero(w.FeedLimit(director,11));
                yield return new WaitForSecondsRealtime(.25f);
                Shot("director");
                Assert.IsTrue(front.StageBack());
                yield return null;
                Assert.IsTrue(front.StageBack());
                yield return new WaitForSecondsRealtime(.6f);
                w.SkipCommute=true;
                w.StartStage();
                yield return new WaitForSecondsRealtime(1.6f);
                Assert.AreEqual(StagePhase.Running,w.StagePhase);
                foreach(var a in w.Crew.Workers) Assert.IsFalse(a.StageHidden || a.StageOut);
                Assert.AreEqual(breadLeft,w.SupplyCount(0));
                Assert.AreEqual(10,w.SupplyCount(11));
                Shot("mine");
            }
            finally
            {
                DeviceSettings.ReduceMotion=oldMotion;
                Application.runInBackground=oldFocus;
                GameBootstrap.TestMode=previous;
            }
        }
    }
}
