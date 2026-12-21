using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class TrainingPlayTests
    {
        private int frame;
        private static void Snapshot(string name)
        {
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrWhiteSpace(dir)) ViewSize.Capture(Path.Combine(dir, name + ".png"));
        }

        private IEnumerator Show(float seconds)
        {
            if (!GameBootstrap.HasArg("-dmTrainingFilm"))
            {
                float until = UiTime.Now + seconds;
                while (UiTime.Now < until) yield return null;
                yield return null;
                yield break;
            }
            for(int i=0;i<Mathf.RoundToInt(GameBootstrap.FixedStepHz * seconds);++i)
            {
                yield return null;
                Snapshot("movie/frame" + (frame++).ToString("D4"));
            }
        }

        private static void Press(RectTransform rt)
        {
            Assert.IsNotNull(rt);
            var btn = rt.GetComponent<Button>();
            Assert.IsTrue(btn != null && btn.isActiveAndEnabled && btn.IsInteractable(), rt.name);
            btn.onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator FirstOfficeShowsRealQuotesAndAllowsOtherPurchases()
        {
            bool prior=GameBootstrap.TestMode;
            try
            {
                GameBootstrap.TestMode=true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w=host.World;
                var front=host.Hud.Front;
                w.Wallet.Earn(100000000);
                DebugWorldTools.SpawnWorker(w,6,0);
                w.AddSupply(0,25);
                w.RequestStageEnd();
                float until=UiTime.Now+10;
                while ((!front.StageHubOpen || front.StageFading) && UiTime.Now<until) yield return null;
                Press(front.StageHubRect(0));
                yield return Show(.8f);
                Assert.IsNull(GameObject.Find("Training allowance"));
                Snapshot("lesson-choices");
                // Stamina meets the prerequisite for the first office offer.
                Press(front.TrainingPageRect(PlayerPage.Backpack));
                yield return Show(.8f);
                var effect=GameObject.Find("Training effect").GetComponent<Text>();
                string first=effect.text;
                Snapshot("lesson-first");
                var next = GameObject.Find("View next upgrade").GetComponent<UiButtonFx>().Owner;
                Assert.AreEqual(ButtonKind.Secondary,next.Kind);
                Press(front.TrainingBuyRect);
                yield return Show(.6f);
                Assert.IsFalse(front.TrainingBuyRect.GetComponent<Button>().IsInteractable());
                Assert.IsFalse(front.TrainingBuyRect.gameObject.activeInHierarchy);
                Assert.NotNull(GameObject.Find("Upgrade applied"));
                Assert.AreEqual(ButtonKind.PaperAction,next.Kind);
                Assert.AreEqual(first,effect.text);
                Assert.IsTrue(w.TrainingOwned(PlayerTraining.Nodes(PlayerPage.Backpack)[0]));
                Snapshot("lesson-bought");
                var afterPurchase = w.Wallet.BalanceCents;
                Press(next.Rt);
                Assert.AreEqual(afterPurchase,w.Wallet.BalanceCents,"Browsing must not spend money");
                Assert.IsNull(GameObject.Find("Upgrade applied"));
                Press(front.TrainingPageRect(PlayerPage.Boots));
                yield return Show(.6f);
                Assert.IsTrue(front.TrainingBuyRect.GetComponent<Button>().IsInteractable());
                Snapshot("lesson-next");
                Press(front.TrainingBuyRect);
                yield return Show(.4f);
                Assert.IsTrue(w.TrainingOwned(PlayerTraining.Nodes(PlayerPage.Boots)[0]));
                Press(front.ManagementRect);
                yield return Show(.65f);
                front.SkillPress("crew.recruit");
                yield return Show(.5f);
                Assert.NotNull(front.SkillBuyRect);
                Assert.IsTrue(front.SkillBuyRect.GetComponent<Button>().IsInteractable());
                Snapshot("lesson-management");
                for(int i=0;i<4 && front.SkillWebOpen;i++) { front.StageBack(); yield return null; }
                yield return Show(.55f);
                Press(GameObject.Find("Office worker 1").GetComponent<RectTransform>());
                yield return Show(.9f);
                Assert.IsTrue(front.StaffOpen);
                Assert.IsNotNull(GameObject.Find("Staff maximum"));
                Assert.IsTrue(GameObject.Find("Staff train Mining").GetComponent<Button>().IsInteractable());
                Snapshot("lesson-worker");
                var target = GameObject.Find("Staff train Mining").GetComponent<UiButtonFx>();
                var stripe = target.transform.parent.Find("Training focus").GetComponent<Image>();
                var pointer = new PointerEventData(EventSystem.current);
                target.OnPointerEnter(pointer);
                yield return Show(.12f);
                Assert.True(stripe.enabled);
                Assert.False(stripe.raycastTarget);
                Snapshot("lesson-training-focus");
                target.OnPointerExit(pointer);
                yield return Show(.12f);
                Assert.False(stripe.enabled);
                Press(GameObject.Find("Staff food").GetComponent<RectTransform>());
                yield return Show(.3f);
                Assert.IsNotNull(GameObject.Find("Staff food max"));
                Assert.IsNotNull(GameObject.Find("Staff food 0"));
                for(int i=1;i<SupplyCatalog.FoodCount;i++) Assert.IsNull(GameObject.Find("Staff food "+i));
                Snapshot("lesson-food");
                Press(GameObject.Find("Staff food back").GetComponent<RectTransform>());
                yield return Show(.3f);
                w.Wallet.Earn(1_000_000_000_000L);
                Press(GameObject.Find("Staff maximum").GetComponent<RectTransform>());
                yield return Show(.3f);
                var worker=front.SelectedStaff;
                long price=w.StaffBatchPrice(worker,StaffStat.Mining,out int levels);
                Assert.AreEqual(GameWorld.StaffMaxLevel,levels);
                var training=GameObject.Find("Staff train Mining").GetComponent<RectTransform>();
                string quote=training.GetComponentInChildren<Text>().text;
                StringAssert.IsMatch(@"^\$\d{1,3}(\.\d{1,2})?B$",quote);
                Assert.AreEqual(UiFmt.Money(price),quote);
                Snapshot("lesson-billions");
                var balance=w.Wallet.BalanceCents;
                Press(training);
                Assert.AreEqual(balance-price,w.Wallet.BalanceCents);
                Assert.AreEqual(GameWorld.StaffMaxLevel,w.StaffLevel(worker,StaffStat.Mining));
                yield return Show(.1f);
                Snapshot("lesson-trained");
            }
            finally { GameBootstrap.TestMode=prior; }
        }

        [UnityTest]
        public IEnumerator InspectAllThreePagesAndBothPrerequisites()
        {
            bool prior = GameBootstrap.TestMode;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                w.Wallet.Earn(1_000_000);
                w.RequestStageEnd();
                float until = UiTime.Now + 10;
                while ((!front.StageHubOpen || front.StageFading) && UiTime.Now < until) yield return null;
                Assert.IsTrue(front.StageHubOpen);
                yield return null;
                Snapshot("wide-room");
                Press(front.StageHubRect(0));
                yield return Show(1);
                void CheckEquipment(PlayerPage page,string glyph)
                {
                    var tab = front.TrainingPageRect(page);
                    var image = tab.Find("Equipment").GetComponent<Image>();
                    Assert.AreSame(MineIcons.Get(glyph),image.sprite);
                    Assert.AreEqual(16f,image.sprite.rect.width);
                    Assert.AreEqual(FilterMode.Point,image.sprite.texture.filterMode);
                    Assert.IsFalse(image.raycastTarget);
                    var box = new Vector3[4];
                    image.rectTransform.GetWorldCorners(box);
                    var camera = ViewSize.Offscreen ? host.CameraCtl.Cam : image.canvas.worldCamera;
                    var a = RectTransformUtility.WorldToScreenPoint(camera,box[0]);
                    var b = RectTransformUtility.WorldToScreenPoint(camera,box[2]);
                    float pixels = (b.x-a.x)/image.sprite.rect.width;
                    Assert.GreaterOrEqual(pixels,1f);
                    Assert.AreEqual(Mathf.Round(pixels),pixels,.01f,page.ToString());
                }
                void CheckEquipmentSet()
                {
                    CheckEquipment(PlayerPage.Pickaxe,"pickaxe");
                    CheckEquipment(PlayerPage.Boots,"boot");
                    CheckEquipment(PlayerPage.Backpack,"backpack");
                }
                CheckEquipmentSet();
                Snapshot("categories");
                Press(front.TrainingPageRect(PlayerPage.Pickaxe));
                yield return Show(.25f);
                Snapshot("opening");
                yield return Show(.75f);
                var passive = GameObject.Find("Training attachment").GetComponent<Text>();
                StringAssert.Contains("32 cm",passive.text);
                Assert.LessOrEqual(passive.preferredWidth,passive.rectTransform.rect.width + .5f);
                CheckEquipmentSet();
                Snapshot("pickaxe");
                var tree = PlayerTraining.Nodes(PlayerPage.Pickaxe);
                Press(front.TrainingBuyRect);
                Assert.AreEqual(32,w.WedgeDiameterCm);
                yield return Show(.75f);
                Press(front.TrainingNodeRect(tree[2]));
                yield return Show(.5f);
                Press(front.TrainingBuyRect);
                yield return Show(.5f);
                Press(front.TrainingNodeRect(tree[3]));
                yield return Show(1);
                Assert.IsFalse(w.TrainingOpen(tree[3]));
                Assert.IsFalse(front.TrainingBuyRect.gameObject.activeInHierarchy);
                var lockedArt = front.TrainingNodeRect(tree[3]).GetComponentInChildren<UiIcon>();
                Assert.That(lockedArt.color.a,Is.InRange(.25f,.4f));
                Snapshot("paired-locked");
                Press(front.TrainingNodeRect(tree[1]));
                yield return Show(.5f);
                Press(front.TrainingBuyRect);
                yield return Show(.75f);
                Assert.IsTrue(w.TrainingOpen(tree[3]));
                Assert.AreEqual(Color.white,lockedArt.color);
                Snapshot("paired-open");
                Press(front.TrainingPageRect(PlayerPage.Boots));
                yield return Show(1.25f);
                Snapshot("boots");
                Press(front.TrainingPageRect(PlayerPage.Backpack));
                yield return Show(1.25f);
                Snapshot("pack");
                Press(front.TrainingBuyRect);
                yield return Show(.75f);
                var pack = PlayerTraining.Nodes(PlayerPage.Backpack);
                Press(front.TrainingNodeRect(pack[1]));
                yield return Show(.5f);
                StringAssert.Contains("50%",passive.text);
                StringAssert.Contains("25 m",passive.text);
                Assert.LessOrEqual(passive.preferredWidth,passive.rectTransform.rect.width + .5f);
                Snapshot("pack-lantern");
                Press(front.TrainingBuyRect);
                Assert.AreEqual(25,w.LanternSignalMeters);
                Assert.AreEqual(32,w.WedgeDiameterCm);
                yield return Show(.5f);
                var scroll = GameObject.Find("Tree viewport").GetComponent<ScrollRect>();
                var bar = scroll.verticalScrollbar;
                Assert.IsNotNull(bar);
                Assert.IsTrue(bar.gameObject.activeInHierarchy && bar.IsInteractable());
                Assert.That(bar.size, Is.GreaterThan(0f).And.LessThan(1f));
                bar.value = .5f;
                yield return null;
                Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(.5f).Within(.01f));
                scroll.verticalNormalizedPosition = 0;
                yield return null;
                Assert.That(bar.value, Is.EqualTo(0f).Within(.01f));
                Press(front.TrainingNodeRect(pack[29]));
                yield return null;
                Snapshot("last");
                Assert.IsFalse(w.TrainingOpen(pack[29]));
                Press(front.ManagementRect);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.IsNull(front.SkillNodeRect("player.range"));
                Assert.IsNotNull(front.SkillNodeRect("crew.recruit"));
                Snapshot("management");
                for (int i=0;i<3 && front.SkillWebOpen;i++)
                {
                    Assert.IsTrue(front.StageBack());
                    yield return null;
                }
                Assert.IsFalse(front.SkillWebOpen);
                yield return null;
                var room = GameObject.Find("Office room").GetComponent<RectTransform>();
                var pan = room.GetComponent<OfficePan>();
                pan.Frame(0);
                yield return null;
                yield return null;
                Assert.Greater(room.anchoredPosition.x, 800);
                Snapshot("annex");
                pan.Frame(1);
                yield return null;
                yield return null;
                Assert.GreaterOrEqual(room.anchoredPosition.x + room.sizeDelta.x * room.localScale.x,
                    host.Hud.LogicalSize.x - .5f);
                Snapshot("wide-exit");
            }
            finally { GameBootstrap.TestMode = prior; }
        }
    }
}
