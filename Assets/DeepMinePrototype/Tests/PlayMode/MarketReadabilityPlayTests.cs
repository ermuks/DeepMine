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
    public sealed class MarketReadabilityPlayTests
    {
        private static void Capture(string label)
        {
            var folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,"market-"+label+".png"));
        }

        private static void Click(GameBootstrap host, string target, bool backdrop = false)
        {
            Canvas.ForceUpdateCanvases();
            var obj = GameObject.Find(target);
            Assert.IsNotNull(obj,target);
            var rect = (RectTransform)obj.transform;
            var point = backdrop ? new Vector2(8,ViewSize.Height/2) : RectTransformUtility.WorldToScreenPoint(
                ViewSize.Offscreen ? host.CameraCtl.Cam : null,rect.TransformPoint(rect.rect.center));
            var e = new PointerEventData(EventSystem.current) { position=point, pressPosition=point };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(e,hits);
            Assert.IsNotEmpty(hits,target);
            Assert.AreSame(obj,hits[0].gameObject,target);
            e.pointerPressRaycast = e.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(obj,e,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(obj,e,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(obj,e,ExecuteEvents.pointerClickHandler);
        }

        private static void Fits(RectTransform card)
        {
            Canvas.ForceUpdateCanvases();
            foreach (var line in card.GetComponentsInChildren<Text>())
            {
                if (string.IsNullOrWhiteSpace(line.text)) continue;
                // Check actual glyph vertices after localization and auto-fit, not a
                // preferred size that ignores the font size chosen by the renderer.
                var mesh = line.canvasRenderer.GetMesh();
                Assert.IsNotNull(mesh,line.name);
                Assert.Greater(mesh.vertexCount,0,line.name+" "+line.text);
                var bounds = mesh.bounds;
                var button = line.GetComponentInParent<Button>();
                var box = button != null ? (RectTransform)button.transform : line.rectTransform;
                Vector2 a = box.InverseTransformPoint(line.transform.TransformPoint(bounds.min));
                Vector2 b = box.InverseTransformPoint(line.transform.TransformPoint(bounds.max));
                Assert.GreaterOrEqual(a.x,box.rect.xMin-2,line.name+" "+line.text);
                Assert.LessOrEqual(b.x,box.rect.xMax+2,line.name+" "+line.text);
                Assert.GreaterOrEqual(a.y,box.rect.yMin-2,line.name+" "+line.text);
                Assert.LessOrEqual(b.y,box.rect.yMax+2,line.name+" "+line.text);
            }
        }

        private static int CheckMinerals(RectTransform panel)
        {
            int count=0;
            foreach (var icon in panel.GetComponentsInChildren<Image>())
            {
                if (icon.name != "Market mineral") continue;
                Assert.IsNotNull(icon.sprite,icon.transform.parent.name);
                ++count;
            }
            Assert.Positive(count);
            return count;
        }

        private static void CheckSaleFrame()
        {
            Canvas.ForceUpdateCanvases();
            var obj = GameObject.Find("Sell all/Next lesson");
            Assert.IsNotNull(obj);
            var frame = obj.GetComponent<Image>();
            Assert.IsTrue(frame.isActiveAndEnabled);
            Assert.IsFalse(frame.raycastTarget);
            var parent = (RectTransform)frame.transform.parent;
            Assert.AreEqual(parent.rect.width,frame.rectTransform.rect.width,.01f);
            Assert.AreEqual(parent.rect.height,frame.rectTransform.rect.height,.01f);
            Assert.Less(Vector3.Distance(parent.TransformPoint(parent.rect.center),
                frame.rectTransform.TransformPoint(frame.rectTransform.rect.center)),.01f);
        }

        [UnityTest]
        public IEnumerator OfficeLessonPointsToSalesOnlyWhenThereIsStockAndACashNeed()
        {
            bool prior = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;++i) yield return null;
                var host = GameBootstrap.Instance;
                Assert.AreNotEqual(SaveSystem.DefaultDirectory,GameBootstrap.ActiveSaveDir);
                host.CloseMainMenu();
                if (!host.IsPaused) host.TogglePause();
                host.TutorialStep = TutorialController.Sell;
                var w = host.World;
                w.Wallet.BalanceCents = 0;
                void Deposit()
                {
                    w.Player.Backpack.Add(1,1,w.Defs.Materials.Get(1).MassGrams);
                    w.SellBackpack(w.Player,w.StageSalePoint);
                    Assert.Positive(w.Market.Grams());
                }
                Deposit();
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.AreEqual(TutorialController.Sell,host.TutorialStep);
                Capture("lesson-desk");
                Click(host,"Open market");
                yield return new WaitForSecondsRealtime(.25f);
                CheckSaleFrame();
                Capture("lesson-sale");
                Click(host,"Sell all");
                yield return new WaitForSecondsRealtime(.45f);
                Assert.AreEqual(TutorialController.Upgrade,host.TutorialStep);
                Assert.Zero(w.Market.Grams());
                Assert.IsNull(GameObject.Find("Sell all/Next lesson"));
                Deposit();
                yield return null;
                yield return null;
                CheckSaleFrame();
                host.TutorialStep = TutorialController.Hire;
                yield return null;
                yield return null;
                CheckSaleFrame();
                w.Wallet.Earn(w.DrawCost(0,1));
                yield return null;
                yield return null;
                Assert.IsNull(GameObject.Find("Sell all/Next lesson"));
                Click(host,"Market close");
            }
            finally { GameBootstrap.TestMode = prior; }
        }

        [UnityTest]
        public IEnumerator ThreeLanguagesShowCrashAndLargeTotalsWithoutMovingTheTransaction()
        {
            bool prior = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                if (!host.IsPaused) host.TogglePause();
                Assert.AreNotEqual(SaveSystem.DefaultDirectory,GameBootstrap.ActiveSaveDir);
                var w = host.World;
                var saved = w.Market.Capture();
                var ids = new byte[] { 1, 2, 3, 4, 5, 9, 20, 37, 38 };
                int width = saved.cells.Length;
                saved.samples = OreMarket.HistorySize;
                saved.history = new int[width*saved.samples];
                saved.elapsed = 0;
                saved.ticker = 32;
                foreach (byte id in ids)
                {
                    saved.cells[id] = id == 20 ? 1L : 4588771111L / id;
                    for (int i=0;i<saved.samples;++i) saved.history[i*width+id] = OreMarket.Par;
                }
                saved.history[1] = 14200;
                saved.history[width+1] = OreMarket.Ceiling;
                saved.history[2*width+1] = OreMarket.Ceiling;
                saved.history[2] = OreMarket.Floor;
                saved.history[3] = OreMarket.Ceiling;
                saved.premiums[2] = "222222222";
                foreach (var lang in new[]{Language.English,Language.Japanese,Language.Korean})
                {
                    host.SetLanguage(lang);
                    w.Market.Restore(saved);
                    yield return new WaitForSecondsRealtime(1.2f);
                    var front = host.Hud.Front;
                    Assert.IsTrue(front.StageHubOpen && !front.StageFading);
                    var weight = GameObject.Find("Stored kg").GetComponent<Text>();
                    StringAssert.EndsWith(" kg",weight.text);
                    Fits(weight.rectTransform);
                    Capture("desk-"+lang);
                    Click(host,"Open market");
                    yield return new WaitForSecondsRealtime(.24f);
                    Assert.IsTrue(front.MarketOpen);
                    var panel = (RectTransform)GameObject.Find("Market panel").transform;
                    Assert.AreEqual(UiFmt.Money(w.MarketQuote()),GameObject.Find("Market total").GetComponent<Text>().text);
                    Assert.AreEqual("+42%",GameObject.Find("Market row 1/Market change").GetComponent<Text>().text);
                    Assert.AreEqual("-71.6%",GameObject.Find("Market row 1/Ceiling drop").GetComponent<Text>().text);
                    Assert.AreEqual("-50%",GameObject.Find("Market row 2/Market change").GetComponent<Text>().text);
                    Assert.AreEqual("+400%",GameObject.Find("Market row 3/Market change").GetComponent<Text>().text);
                    Capture("limit-"+lang);
                    Fits(panel);
                    int shown = CheckMinerals(panel);
                    w.Market.Advance(3.2);
                    yield return null;
                    yield return null;
                    Assert.IsNull(GameObject.Find("Ceiling drop"));
                    Click(host,"Market next");
                    yield return new WaitForSecondsRealtime(.22f);
                    Fits(panel);
                    var amount = GameObject.Find("Market row 1/Market kg").GetComponent<Text>();
                    Assert.AreEqual("<0.001",amount.text);
                    Capture("small-"+lang);
                    shown += CheckMinerals(panel);
                    int tradable = 0;
                    foreach (var ore in w.Defs.Materials.ById)
                        if (ore != null && ore.SellCents > 0) ++tradable;
                    while (GameObject.Find("Market next").GetComponent<Button>().IsInteractable())
                    {
                        Assert.Less(shown,tradable);
                        Click(host,"Market next");
                        yield return new WaitForSecondsRealtime(.22f);
                        Fits(panel);
                        shown += CheckMinerals(panel);
                    }
                    Assert.AreEqual(tradable,shown);
                    Click(host,"Market shade",true);
                    Assert.IsFalse(front.MarketOpen);
                    Assert.Zero(w.Market.Trades);
                    Assert.AreEqual(1,w.Market.Count(20));
                }
            }
            finally { GameBootstrap.TestMode = prior; }
        }
    }
}
