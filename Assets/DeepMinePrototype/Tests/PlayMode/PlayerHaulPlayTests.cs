using System.Collections;
using System.IO;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class PlayerHaulPlayTests
    {
        private static void Capture(string name)
        {
            var folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            ViewSize.Capture(Path.Combine(folder, "haul-" + name + ".png"));
        }

        private static IEnumerator Until(System.Func<bool> condition, string message)
        {
            float watchdog = Time.realtimeSinceStartup + 45;
            while (!condition() && Time.realtimeSinceStartup < watchdog) yield return null;
            Assert.IsTrue(condition(), message);
            yield return null;
        }

        private static T Control<T>(string name) where T : Behaviour
        {
            var obj = GameObject.Find(name);
            Assert.IsNotNull(obj, name);
            var component = obj.GetComponent<T>();
            Assert.IsTrue(component != null && component.isActiveAndEnabled, name);
            return component;
        }

        private static Rect BoundsOf(Component control)
        {
            var rt = control.GetComponent<RectTransform>();
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var cam = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var low = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            var high = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            Assert.That(high.x - low.x, Is.GreaterThan(0f), control.name);
            Assert.That(high.y - low.y, Is.GreaterThan(0f), control.name);
            Assert.That(low.x, Is.GreaterThanOrEqualTo(-1f), control.name);
            Assert.That(low.y, Is.GreaterThanOrEqualTo(-1f), control.name);
            Assert.That(high.x, Is.LessThanOrEqualTo(ViewSize.Width + 1f), control.name);
            Assert.That(high.y, Is.LessThanOrEqualTo(ViewSize.Height + 1f), control.name);
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private static void Load(GameWorld w)
        {
            byte soil = w.Defs.Materials.IdOf("Soil");
            long unit = w.Defs.Materials.Get(soil).MassGrams;
            var bag = w.Player.Backpack;
            bag.Add(soil, bag.CapacityGrams / unit + 1, unit);
            Assert.IsTrue(bag.IsFull);
        }

        private GameBootstrap host;
        private bool previous, background, reduced;

        [UnitySetUp]
        public IEnumerator StartAtOffice()
        {
            previous = GameBootstrap.TestMode;
            background = Application.runInBackground;
            reduced = DeviceSettings.ReduceMotion;
            GameBootstrap.TestMode = true;
            Application.runInBackground = true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 24; ++i) yield return null;
            host = GameBootstrap.Instance;
            Assert.IsFalse(host.AutosaveEnabled);
            Assert.AreNotEqual(Path.GetFullPath(SaveSystem.DefaultDirectory), Path.GetFullPath(GameBootstrap.ActiveSaveDir));
            host.CloseMainMenu();
            host.SetLanguage(Language.Korean);
            host.SetSpeed(1);
            if (host.IsPaused) host.TogglePause();
            DeviceSettings.ReduceMotion = true;
            var w = host.World;
            Assert.IsTrue(w.ContinuousMining);
            if (!GameBootstrap.HasArg("-dmTimedShifts")) w.EnableTimedShifts();
            Assert.IsTrue(w.TimedShifts);
            var front = host.Hud.Front;
            yield return Until(() => front.StageHubOpen && !front.StageFading &&
                !front.StagePageOpen && GameObject.Find("Office exit") != null, "Opening office");
            Assert.Zero(w.Crew.Count);
            Assert.Zero(w.Wallet.BalanceCents.Sign);
            Assert.Zero(w.Market.Grams());
        }

        [TearDown]
        public void Restore()
        {
            GameBootstrap.TestMode = previous;
            Application.runInBackground = background;
            DeviceSettings.ReduceMotion = reduced;
        }

        private static void Press(Button button)
        {
            Assert.IsTrue(button.IsInteractable(), button.name);
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current) { position = BoundsOf(button).center };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, button.name);
            Assert.AreSame(button, hits[0].gameObject.GetComponentInParent<Button>(),
                button.name + " blocked by " + hits[0].gameObject.name);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private IEnumerator Depart()
        {
            Press(Control<Button>("Office exit"));
            yield return StagePlayWait.AfterDeparture(host);
            var w = host.World;
            Assert.IsTrue(w.OnShift);
            w.Player.CancelAll(w);
            w.Nav.NodeOfFoot(10, 0, out int nx, out int ny);
            w.Player.Motor.Teleport(w.Nav, nx, ny);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            host.CameraCtl.LookAt(10, .35);
        }

        private static WorkerAgent HireFirst(GameWorld w)
        {
            for (int i = 0; i < DrawCatalog.FirstGuarantee && w.Crew.Count == 0; ++i)
            {
                long cost = w.DrawCost(0, 1);
                w.Wallet.Earn(cost);
                Assert.IsTrue(w.TryDraw(0, 1, cost, out _));
            }
            Assert.AreEqual(1, w.Crew.Count);
            return w.Crew.Workers[0];
        }

        [UnityTest]
        public IEnumerator SoloReturnDepositsAtPostAndWalksBackWithoutPayment()
        {
            var w = host.World;
            yield return Depart();
            var p = w.Player;
            int nx = p.Motor.Nx, ny = p.Motor.Ny;
            Load(w);
            long load = p.Backpack.MassGrams;
            int deposits = 0;
            w.Sold += (actor, receipt, post) =>
            {
                if (actor != p) return;
                Assert.NotNull(post);
                Assert.AreSame(w.Facilities.SalePointAtFoot(p.Motor.X, p.Motor.Y), post);
                Assert.AreEqual(load, receipt.GramsSold);
                Assert.Zero(receipt.TotalCents.Sign);
                ++deposits;
            };
            yield return new WaitForSecondsRealtime(.55f);
            var button = Control<Button>("HaulReturn");
            var action = Control<Text>("PackQuote");
            Assert.IsNull(GameObject.Find("HaulGive"));
            Assert.AreEqual("귀환 입고", action.text);
            var tip = action.GetComponentInParent<UiTip>();
            host.Hud.FillTip(tip);
            StringAssert.Contains(UiFmt.Money(w.Market.Estimate(p.Backpack, w.SellMultiplierPermille)), tip.Status);
            Assert.Zero(deposits);
            Assert.Zero(w.Market.Grams());
            Assert.AreEqual(load, p.Backpack.MassGrams);
            Capture("full");
            Press(button);
            Assert.IsTrue(p.ReturningWithOre);
            Assert.Zero(w.Wallet.BalanceCents.Sign);
            yield return Until(() => p.Motor.Nx != nx && action.text == "운반 중" && deposits == 0,
                "Physical trip before the deposit");
            Capture("return");
            yield return Until(() => deposits == 1 && p.ReturningWithOre && action.text == "복귀 중",
                "The backpack empties at the depot and the player heads back");
            Assert.AreEqual(load, w.Market.Grams());
            Assert.IsTrue(p.Backpack.IsEmpty);
            yield return Until(() => !p.ReturningWithOre && !button.IsInteractable(), "Back at the work site");
            Assert.AreEqual(nx, p.Motor.Nx);
            Assert.AreEqual(ny, p.Motor.Ny);
            Assert.AreEqual(1, deposits);
            Assert.Zero(w.Market.Trades);
            Assert.Zero(w.Wallet.BalanceCents.Sign);
        }

        [UnityTest]
        public IEnumerator NearbyWorkerAcceptsOnlyWhatFitsWithoutDepositingOrPaying()
        {
            var w = host.World;
            var worker = HireFirst(w);
            w.Crew.StopWork(worker);
            yield return Depart();
            var p = w.Player;
            var before = w.Wallet.BalanceCents;
            var sell = Control<Button>("HaulReturn");
            var give = Control<Button>("HaulGive");
            Assert.IsFalse(BoundsOf(sell).Overlaps(BoundsOf(give)));
            var originalGive = BoundsOf(give);
            Assert.AreEqual("인계", give.GetComponentInChildren<Text>().text);
            Assert.IsFalse(give.IsInteractable());
            // Keep the worker beside the player during HUD refresh without
            // pausing the world or bypassing the receiver's eligibility test.
            w.Nav.NodeOfFoot(11, 0, out int wx, out int wy);
            worker.Motor.Teleport(w.Nav, wx, wy);
            w.Crew.StageBegin(worker);
            worker.DecisionTimer = 10;
            host.CameraCtl.LookAt(10.5, .35);
            long workerMass = worker.Backpack.MassGrams;
            byte soil = w.Defs.Materials.IdOf("Soil");
            long unit = w.Defs.Materials.Get(soil).MassGrams;
            long cells = System.Math.Min(p.Backpack.CapacityGrams, worker.Backpack.FreeGrams) / 2 / unit;
            Assert.Greater(cells, 0);
            p.Backpack.Add(soil, cells, unit);
            long load = p.Backpack.MassGrams;
            yield return Until(() => give.isActiveAndEnabled && give.IsInteractable(), "Nearby receiver");
            Capture("nearby");
            Press(give);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.AreEqual(workerMass + load, worker.Backpack.MassGrams);
            Assert.AreEqual(before, w.Wallet.BalanceCents);
            Assert.Zero(w.Market.Grams());
            Assert.Zero(w.Market.Trades);
            yield return Until(() => !give.IsInteractable(), "Disable handoff with an empty bag");
            Assert.IsTrue(give.isActiveAndEnabled);
            Assert.IsFalse(sell.IsInteractable());
            Assert.AreEqual(originalGive.center.x, BoundsOf(give).center.x, 1f);
            Assert.AreEqual(originalGive.center.y, BoundsOf(give).center.y, 1f);
            Capture("transferred");

            // A second full load no longer fits. Leave precisely the
            // unaccepted cells in the player's pack, without a receipt.
            long preload = (worker.Backpack.FreeGrams - p.Backpack.CapacityGrams / 3) / unit;
            if (preload > 0) worker.Backpack.Add(soil, preload, unit);
            worker.DecisionTimer = 10;
            Load(w);
            workerMass = worker.Backpack.MassGrams;
            load = p.Backpack.MassGrams;
            long transferable = worker.Backpack.FreeGrams / unit * unit;
            Assert.Greater(transferable, 0);
            Assert.Less(transferable, load);
            yield return Until(() => give.IsInteractable(), "Partial handoff");
            Press(give);
            Assert.AreEqual(load - transferable, p.Backpack.MassGrams);
            Assert.AreEqual(workerMass + transferable, worker.Backpack.MassGrams);
            Assert.Zero(w.Market.Grams());
            Assert.Zero(w.Market.Trades);
            Assert.AreEqual(before, w.Wallet.BalanceCents);
            yield return Until(() => !give.IsInteractable(), "No room for another handoff");
            Capture("partial");
        }

        [UnityTest]
        public IEnumerator CartIndicatorChangesAtHalfAndOnlyNearbyCartsCollect()
        {
            var w = host.World;
            HireFirst(w);
            w.Wallet.Earn(200000000);
            var save = SaveSystem.Capture(w, null);
            save.workshop.iron = save.workshop.copper = save.workshop.crystal = 200;
            SaveSystem.Apply(w, save);
            Assert.IsTrue(w.MakeGear(w.Crew.Workers[0], StaffGear.Cart));
            var driver = w.Crew.CartDriver;
            Assert.IsNotNull(driver);
            w.Crew.StopWork(driver);
            yield return Depart();
            var p = w.Player;
            w.Nav.NodeOfFoot(14, 0, out int dx, out int dy);
            driver.Motor.Teleport(w.Nav, dx, dy);
            host.CameraCtl.LookAt(12, .35);
            var cash = w.Wallet.BalanceCents;
            var bag = p.Backpack;
            byte soil = w.Defs.Materials.IdOf("Soil");
            byte sand = w.Defs.Materials.IdOf("Sand");
            long unit = w.Defs.Materials.Get(soil).MassGrams;
            bag.Add(sand, 10, w.Defs.Materials.Get(sand).MassGrams);
            bag.Add(soil, 1655, unit);
            Assert.AreEqual(bag.CapacityGrams / 2 - unit, bag.MassGrams);
            var value = Control<Text>("PackValue");
            yield return Until(() => GameObject.Find("CartPickupMark") != null && value.text == "2.4985",
                "Below half must not round to 2.5 kg");
            var mark = Control<Image>("CartPickupMark");
            var tip = Control<UiTip>("BarsHit");
            var card = Control<Text>("PackValue").transform.parent;
            var pack = UiKit.Ic("backpack");
            var glyph = System.Array.Find(card.GetComponentsInChildren<Image>(), i => i.sprite == pack);
            Assert.IsNotNull(glyph, "Backpack glyph below the threshold");
            Assert.AreEqual(Theme.Bone, mark.color);
            Assert.IsFalse(mark.raycastTarget);
            Assert.AreEqual(BoundsOf(mark.transform.parent).center.x, BoundsOf(mark).center.x, 1f);
            host.Hud.FillTip(tip);
            const string hint = "절반 이상 차면 가까이 온 수레가 실어 가요.";
            StringAssert.Contains(hint, tip.Desc);
            StringAssert.Contains("배낭 2.4985 / 5" + UiFmt.Nb + "kg", tip.Desc);
            Capture("cart-below");
            var give = Control<Button>("HaulGive");
            Assert.IsFalse(give.IsInteractable());
            var disabled = give.GetComponentInChildren<UiTip>();
            StringAssert.Contains(hint, disabled.Status);
            bag.Add(soil, 1, unit);
            Assert.AreEqual(.5f, bag.Fill01);
            var cart = MineArt.HaulCart(w.Crew.DriverRank(driver), true);
            yield return Until(() => value.text == "2.5" && glyph.sprite == cart && mark.color == Theme.Positive,
                "Half-load cart glyph");
            Assert.IsTrue(glyph.preserveAspect);
            Assert.AreEqual(Color.white, glyph.color);
            host.Hud.FillTip(tip);
            StringAssert.Contains(hint, tip.Desc);
            StringAssert.Contains("배낭 2.5 / 5" + UiFmt.Nb + "kg", tip.Desc);
            Assert.AreEqual(bag.CapacityGrams / 2, bag.MassGrams);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            Capture("cart-half");
            bag.Remove(soil, 1, unit);
            yield return Until(() => value.text == "2.4985" && glyph.sprite == pack && mark.color == Theme.Bone,
                "Back below half");
            Assert.AreEqual(Theme.Mid, glyph.color);
            w.Nav.NodeOfFoot(11, 0, out int wx, out int wy);
            driver.Motor.Teleport(w.Nav, wx, wy);
            w.Crew.StageBegin(driver);
            driver.DecisionTimer = 10;
            long initial = driver.Backpack.MassGrams;
            yield return new WaitForSecondsRealtime(.2f);
            Assert.AreEqual(initial, driver.Backpack.MassGrams);
            Assert.AreEqual(bag.CapacityGrams / 2 - unit, bag.MassGrams);
            bag.Add(soil, 1, unit);
            yield return Until(() => bag.IsEmpty && glyph.sprite == pack, "Automatic pickup at half capacity");
            Assert.AreEqual(initial + bag.CapacityGrams / 2, driver.Backpack.MassGrams);
            Assert.Zero(w.Market.Grams());
            Assert.Zero(w.Market.Trades);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            Capture("cart-collected");
        }
    }
}
