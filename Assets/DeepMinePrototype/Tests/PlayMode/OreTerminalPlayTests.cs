using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class OreTerminalPlayTests
    {
        private static void Shot(string name)
        {
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir, "terminal-" + name + ".png"));
        }

        private static PointerEventData Target(string name, out Button button)
        {
            Canvas.ForceUpdateCanvases();
            var go = GameObject.Find(name);
            Assert.NotNull(go, name);
            button = go.GetComponent<Button>();
            Assert.IsTrue(button != null && button.IsActive() && button.IsInteractable(), name);
            var rect = (RectTransform)go.transform;
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var e = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(e, hits);
            Assert.IsNotEmpty(hits, name);
            Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(), name+" covered by "+hits[0].gameObject.name);
            return e;
        }

        private static void Press(string name)
        {
            var e = Target(name, out var button);
            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.pointerClickHandler);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator NewOfficeCrewDeliversAndTradesAtWallClockPrices()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0; i<24; ++i) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                if(host.IsPaused) host.TogglePause();
                Assert.AreNotEqual(SaveSystem.DefaultDirectory, GameBootstrap.ActiveSaveDir);
                yield return new WaitForSecondsRealtime(1.2f);
                var w=host.World;
                var cash=w.Wallet.BalanceCents;
                var paid=w.Wallet.SpentBy[(int)SpendKind.Upkeep];
                var earned=w.Wallet.LifetimeEarnedCents;
                Assert.Zero(w.Market.Trades);
                Assert.IsTrue(host.Hud.Front.StageHubOpen);
                var start=Time.unscaledTimeAsDouble;
                var quote=w.Market.TickIndex;
                var remaining=w.Market.SecondsLeft;
                host.SetSpeed(10);
                while(w.Market.TickIndex==quote && Time.unscaledTimeAsDouble-start<13) yield return null;
                Assert.AreEqual(quote+1,w.Market.TickIndex);
                Assert.AreEqual(remaining,Time.unscaledTimeAsDouble-start,.15+Time.unscaledDeltaTime);
                while(w.Market.Grams()==0 && Time.unscaledTimeAsDouble-start<90) yield return null;
                Assert.Positive(w.CrewSales,"First delivery must be a real trip");
                Assert.Positive(w.Market.Grams());
                Assert.Zero(w.Player.LifetimeStrikes);
                Assert.AreEqual(earned,w.Wallet.LifetimeEarnedCents,"Physical delivery cannot pay directly");
                Assert.AreEqual(cash-(w.Wallet.SpentBy[(int)SpendKind.Upkeep]-paid),w.Wallet.BalanceCents);
                host.SetSpeed(1);
                yield return new WaitForSecondsRealtime(.35f);
                Shot("first-delivery");
                Press("Open market");
                yield return new WaitForSecondsRealtime(.5f);
                Assert.IsTrue(host.Hud.Front.MarketOpen);
                quote=w.Market.TickIndex;
                start=Time.unscaledTimeAsDouble;
                while(w.Market.TickIndex==quote && Time.unscaledTimeAsDouble-start<12) yield return null;
                Assert.AreEqual(quote+1,w.Market.TickIndex,"Ticker stops if the monitor pauses the game");
                yield return null;
                Shot("first-price");
                var total=w.MarketQuote();
                Assert.Positive(total.Sign);
                var beforeTrade=w.Wallet.BalanceCents;
                var due=System.Numerics.BigInteger.Min(w.Wallet.ArrearsCents,total);
                Press("Sell all");
                Assert.AreEqual(earned+total,w.Wallet.LifetimeEarnedCents);
                Assert.AreEqual(beforeTrade+total-due,w.Wallet.BalanceCents);
                Assert.Zero(w.Market.Grams());
                Assert.IsTrue(FrontEnd.StepDone(w,1));
                Shot("first-sale");
            }
            finally { GameBootstrap.TestMode = previous; }
        }

        [UnityTest]
        public IEnumerator PauseBeforeOpeningAndSellAcrossPagesAtOrAboveBase()
        {
            bool previous = GameBootstrap.TestMode;
            bool isolated = AutomationInput.Isolated;
            bool background = Application.runInBackground;
            var behavior = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
#endif
            Keyboard keys = null;
            try
            {
                GameBootstrap.TestMode = true;
                Application.runInBackground = true;
                AutomationInput.Isolate(nameof(OreTerminalPlayTests));
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0; i<24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                Assert.AreNotEqual(SaveSystem.DefaultDirectory,GameBootstrap.ActiveSaveDir);
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                yield return new WaitForSecondsRealtime(1.2f);
                var w = host.World;
                keys = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "MarketKeys");
                IEnumerator PauseKey()
                {
                    InputSystem.QueueStateEvent(keys,new KeyboardState(Key.P));
                    yield return null;
                    InputSystem.QueueStateEvent(keys,new KeyboardState());
                    yield return null;
                }
                yield return PauseKey();
                Assert.IsTrue(host.IsPaused);
                var pausedTime = w.Clock.SimTime;

                var saved = w.Market.Capture();
                foreach (byte id in new byte[]{1,2,3,4,5,9,20})
                {
                    saved.cells[id] = 2000;
                    saved.history[id] = OreMarket.Par - 1;
                }
                saved.history[1] = OreMarket.Par;
                saved.history[20] = 14200;
                saved.premiums[20] = "123";
                saved.premiums[2] = "99999";
                w.Market.Restore(saved);
                yield return new WaitForSecondsRealtime(.3f);
                var firstWeight = GameObject.Find("Stored kg").GetComponent<Text>().text;
                saved.cells[2] += 1000;
                w.Market.Restore(saved);
                yield return new WaitForSecondsRealtime(.3f);
                var weight = GameObject.Find("Stored kg").GetComponent<Text>().text;
                Assert.AreNotEqual(firstWeight,weight);
                Shot("batch-desk");
                var cash = w.Wallet.BalanceCents;
                var earned = w.Wallet.LifetimeEarnedCents;
                var mass = w.Market.Grams();
                var seconds = w.Market.SecondsLeft;
                Press("Open market");
                yield return new WaitForSecondsRealtime(.25f);
                Assert.IsTrue(host.IsPaused && host.Hud.Front.MarketOpen);
                Assert.AreEqual(weight,GameObject.Find("Market weight").GetComponent<Text>().text);
                Assert.AreEqual(2,w.Market.KindsAtPar());
                Shot("batch-ready");

                // Reprice while held. A stale click must neither sell nor move the targets.
                var down = Target("Sell at base",out var filter);
                var all = Target("Sell all",out _).position;
                ExecuteEvents.Execute(filter.gameObject,down,ExecuteEvents.pointerDownHandler);
                saved.history[20] = 12500;
                ++saved.ticker;
                w.Market.Restore(saved);
                yield return null;
                yield return null;
                ExecuteEvents.Execute(filter.gameObject,down,ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(filter.gameObject,down,ExecuteEvents.pointerClickHandler);
                Assert.Zero(w.Market.Trades);
                Assert.AreEqual(cash,w.Wallet.BalanceCents);
                Assert.AreEqual(mass,w.Market.Grams());
                StringAssert.Contains("시세 변경",GameObject.Find("Market receipt").GetComponent<Text>().text);
                Assert.AreEqual(down.position,Target("Sell at base",out _).position);
                Shot("batch-repriced");
                Press("Market next");
                yield return new WaitForSecondsRealtime(.25f);
                Assert.AreEqual("+25%",GameObject.Find("Market row 1/Market change").GetComponent<Text>().text);
                var expected = w.MarketQuote(1)+w.MarketQuote(20);
                StringAssert.Contains(UiFmt.Money(expected),filter.GetComponentInChildren<Text>().text);
                StringAssert.Contains("2종",filter.GetComponentInChildren<Text>().text);
                w.Wallet.ArrearsCents = 100;
                Assert.IsTrue(expected>100);
                long eligible = w.Market.Grams(1)+w.Market.Grams(20);
                Press("Sell at base");
                Assert.AreEqual(1,w.Market.Trades);
                Assert.AreEqual(earned+expected,w.Wallet.LifetimeEarnedCents);
                Assert.AreEqual(cash+expected-100,w.Wallet.BalanceCents);
                Assert.IsTrue(w.Wallet.ArrearsCents.IsZero);
                Assert.Zero(w.Market.Count(1));
                Assert.Zero(w.Market.Count(20));
                Assert.AreEqual(mass-eligible,w.Market.Grams());
                Assert.AreEqual(saved.cells[2],w.Market.Count(2));
                Assert.IsTrue(w.Market.Premium(2)==99999);
                Assert.IsFalse(filter.IsInteractable());
                yield return new WaitForSecondsRealtime(.25f);
                Assert.AreEqual(all,Target("Sell all",out _).position);
                Shot("batch-kept");
                var remainder = w.MarketQuote();
                Press("Sell all");
                Assert.AreEqual(cash+expected-100+remainder,w.Wallet.BalanceCents);
                Assert.AreEqual(2,w.Market.Trades);
                Assert.Zero(w.Market.Grams());
                Press("Market close");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsNull(GameObject.Find("Stored kg"));
                Assert.IsTrue(host.IsPaused && !host.Hud.Front.MarketOpen);
                Assert.AreEqual(saved.ticker,w.Market.TickIndex);
                Assert.AreEqual(seconds,w.Market.SecondsLeft);
                Assert.AreEqual(pausedTime,w.Clock.SimTime);
                yield return PauseKey();
                Assert.IsFalse(host.IsPaused);
                yield return new WaitForSecondsRealtime(.2f);
                Assert.IsTrue(w.Market.TickIndex>saved.ticker || w.Market.SecondsLeft<seconds);
                Assert.Greater(w.Clock.SimTime,pausedTime);
            }
            finally
            {
                if (keys != null && keys.added) InputSystem.RemoveDevice(keys);
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
#endif
                InputSystem.settings.backgroundBehavior = behavior;
                if (!isolated) AutomationInput.Release();
                Application.runInBackground = background;
                GameBootstrap.TestMode = previous;
            }
        }

        [UnityTest]
        public IEnumerator DeliverInspectRepriceTradeAndClose()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0; i<24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                Assert.AreNotEqual(SaveSystem.DefaultDirectory, GameBootstrap.ActiveSaveDir);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                yield return new WaitForSecondsRealtime(1.3f);
                Assert.IsTrue(front.StageHubOpen);
                w.Upgrades.SetLevel("player.backpack",1);
                w.Wallet.Earn(50000000);
                var cash = w.Wallet.BalanceCents;
                for (byte i=1; i<=9; ++i)
                    w.Player.Backpack.Add(i, 5500/i, w.Defs.Materials.Get(i).MassGrams);
                w.SellBackpack(w.Player, w.StageSalePoint);
                Assert.AreEqual(cash,w.Wallet.BalanceCents);
                w.Market.Advance(180);
                yield return new WaitForSecondsRealtime(.4f);
                Shot("desk");
                Press("Open market");
                yield return new WaitForSecondsRealtime(.42f);
                Shot("prices");
                Assert.IsTrue(front.MarketOpen);
                Assert.IsTrue(front.StageBack());
                yield return null;
                Assert.IsFalse(front.MarketOpen);
                Press("Open market");
                yield return new WaitForSecondsRealtime(.32f);
                Press("Market next");
                yield return null;
                Shot("page-two");
                Press("Market previous");
                yield return null;
                // A price update between press and release cannot silently trade.
                var e = Target("Sell all", out var all);
                ExecuteEvents.Execute(all.gameObject, e, ExecuteEvents.pointerDownHandler);
                w.Market.Advance(10);
                yield return null;
                ExecuteEvents.Execute(all.gameObject, e, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(all.gameObject, e, ExecuteEvents.pointerClickHandler);
                Assert.AreEqual(cash, w.Wallet.BalanceCents);
                Assert.Zero(w.Market.Trades);
                yield return new WaitForSecondsRealtime(.2f);
                Shot("repriced");
                var first = w.MarketQuote(1);
                Assert.Greater(first.Sign,0);
                Press("Sell ore 1");
                Assert.AreEqual(cash + first,w.Wallet.BalanceCents);
                Assert.Zero(w.Market.Count(1));
                Assert.Greater(w.Market.Count(2),0);
                yield return new WaitForSecondsRealtime(.18f);
                Shot("individual");
                var before = w.MarketUnitPrice(5);
                var price = w.Upgrades.NextCost(w.Defs.GetUpgrade("economy.sell"));
                var balance = w.Wallet.BalanceCents;
                Press("Upgrade sale value");
                Assert.AreEqual(balance-price,w.Wallet.BalanceCents);
                Assert.IsTrue(w.MarketUnitPrice(5) > before);
                yield return new WaitForSecondsRealtime(.18f);
                var proceeds = w.MarketQuote();
                var priorCash = w.Wallet.BalanceCents;
                Press("Sell all");
                Assert.AreEqual(priorCash+proceeds,w.Wallet.BalanceCents);
                Assert.AreEqual(2,w.Market.Trades);
                Assert.Zero(w.Market.Grams());
                Shot("sold");
                // Unpaid upkeep reduces cash, never the gross value of the trade.
                w.Player.Backpack.Add(1,1000,w.Defs.Materials.Get(1).MassGrams);
                w.SellBackpack(w.Player,w.StageSalePoint);
                w.Wallet.ArrearsCents=100;
                yield return null;
                priorCash=w.Wallet.BalanceCents;
                proceeds=w.MarketQuote();
                Assert.IsTrue(proceeds>100);
                Press("Sell all");
                Assert.AreEqual(priorCash+proceeds-100,w.Wallet.BalanceCents);
                Assert.IsTrue(w.Wallet.ArrearsCents.IsZero);
                var receipt=GameObject.Find("Market receipt").GetComponent<Text>();
                StringAssert.Contains("미납 유지비 $1",receipt.text);
                StringAssert.Contains("+"+UiFmt.Money(proceeds-100),receipt.text);
                Shot("upkeep");
                Press("Market close");
                Assert.IsFalse(front.MarketOpen);
                yield return null;
            }
            finally { GameBootstrap.TestMode = previous; }
        }
    }
}
