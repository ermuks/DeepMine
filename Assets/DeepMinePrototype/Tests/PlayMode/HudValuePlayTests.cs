using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class HudValuePlayTests
    {
        static Text Label(string name)
        {
            GameObject obj = GameObject.Find(name);
            Assert.IsNotNull(obj, name);
            return obj.GetComponent<Text>();
        }

        static IEnumerator Frame(string name, string kg, string limit, bool over = false)
        {
            yield return new WaitForSecondsRealtime(.45f);
            yield return null;
            var w = GameBootstrap.Instance.World;
            Assert.IsNull(GameObject.Find("StaminaValue"));
            Assert.IsNull(GameObject.Find("StaminaLimit"));
            Text pack = Label("PackValue"), packLimit = Label("PackLimit");
            Text mode = null, charge = null;
            if (w.AutoDynamiteUnlocked)
            {
                mode = Label("AutoMiningMode");
                charge = Label("AutoMiningValue");
                bool active = w.AutoMiningTimeLeft > 0f;
                var loc = w.Defs.Loc;
                Assert.AreEqual(loc.T(active ? "stage.auto.running" : "stage.auto.charge"), mode.text);
                Assert.AreEqual(active ? loc.F("fmt.span_s", Mathf.CeilToInt(w.AutoMiningTimeLeft)) :
                    w.AutoMiningCharge + " / " + GameWorld.AutoMiningChargeHits, charge.text);
                Assert.AreEqual(charge.rectTransform.position.x, packLimit.rectTransform.position.x, .1f);
            }
            else
            {
                Assert.IsNull(GameObject.Find("AutoMiningMode"));
                Assert.IsNull(GameObject.Find("AutoMiningValue"));
            }
            Assert.AreEqual(kg, pack.text);
            Assert.AreEqual("/ " + limit + UiFmt.Nb + "kg", packLimit.text);
            Assert.AreEqual(over ? Theme.Amber : Theme.Bone, pack.color);
            foreach (Text label in new[] { mode, charge, pack, packLimit })
            {
                if (label == null) continue;
                Assert.IsTrue(label.isActiveAndEnabled, label.name);
                Assert.LessOrEqual(label.preferredWidth, label.rectTransform.rect.width + .5f, label.text);
            }
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, "hud-" + name + ".png"));
        }

        static void Collect(GameWorld world, int id)
        {
            world.Relics[id].Revealed = true;
            Assert.IsTrue(world.CollectRelic(id));
        }

        static string CheckQuote(GameBootstrap host)
        {
            var w = host.World;
            var cents = w.Market.Estimate(w.Player.Backpack, w.SellMultiplierPermille);
            Text quote = Label("PackQuote");
            var sellTip = quote.GetComponentInParent<UiTip>();
            var barsTip = GameObject.Find("BarsHit").GetComponent<UiTip>();
            host.Hud.FillTip(sellTip);
            host.Hud.FillTip(barsTip);
            Assert.AreEqual(w.Defs.Loc.T(w.PlayerAtStageSalePoint ? "haul.here" : "haul.sell"), quote.text);
            StringAssert.Contains(UiFmt.Money(cents), sellTip.Status);
            StringAssert.Contains(UiFmt.Money(cents), barsTip.Desc);
            return sellTip.Status;
        }

        [UnityTest]
        public IEnumerator ShowValuesAndRefreshRelicLimitsWithoutChangingTheLoad()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                Assert.AreEqual(Path.Combine(Path.GetTempPath(), "deepmine_playmode_tests"), GameBootstrap.ActiveSaveDir);
                var host = GameBootstrap.Instance;
                var w = host.World;
                Assert.IsTrue(w.ContinuousMining);
                host.CloseMainMenu();
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                if (!host.IsPaused) host.TogglePause();
                var player = w.Player;
                var bag = player.Backpack;
                yield return Frame("empty", "0", "5");
                w.Upgrades.SetLevel("player.dynamite", 1);
                w.RestoreAutoMining(12, 0, 0);
                bag.Add(1, 1000, w.Defs.Materials.Get(1).MassGrams);
                yield return Frame("before", "1.5", "5");
                Collect(w, RelicCatalog.Seed);
                Collect(w, RelicCatalog.Strap);
                yield return Frame("limits", "1.5", "6.25");
                string before = CheckQuote(host);
                Collect(w, RelicCatalog.Scales);
                Collect(w, RelicCatalog.Compass);
                w.RestoreAutoMining(0, 47.5, 12.5);
                host.Hud.TogglePlayerDetail();
                yield return Frame("detail", "1.5", "6.25");
                StringAssert.Contains(w.Stage.digSizes[player.RangeLevel] + " cm", Label("ToolSpec").text);
                Assert.AreNotEqual(before, CheckQuote(host));
                host.Hud.TogglePlayerDetail();
                bag.MassGrams = bag.CapacityGrams - 1;
                yield return Frame("last", "6.24999", "6.25");
                w.RestoreAutoMining(0, 0, 0);
                bag.Add(1, 100, w.Defs.Materials.Get(1).MassGrams);
                yield return Frame("overflow", "6.4", "6.25", true);
                bag.CapacityGrams = 2340L * 1000 * w.Stage.valueDivisor;
                bag.MassGrams = bag.CapacityGrams + 1;
                yield return Frame("heavy", "2340.00001", "2340", true);
            }
            finally
            {
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
