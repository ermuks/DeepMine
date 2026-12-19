using System.Globalization;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class RelicReceiptTests
    {
        private static RelicState Claim(GameWorld w, int id)
        {
            w.Relics[id].Revealed = true;
            Assert.IsTrue(w.CollectRelic(id));
            Assert.IsFalse(w.CollectRelic(id), "A repeat claim cannot grant or queue twice");
            return w.Relics[id];
        }

        private static GameWorld Reload(SaveData data)
        {
            var w = TestWorlds.New((ulong)data.seed);
            SaveSystem.Apply(w, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)));
            return w;
        }

        private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        [Test]
        public void UnreadBatchKeepsClaimOrderAndOriginalValuesAcrossUpgradesAndReloads()
        {
            var w = TestWorlds.New();
            Assert.IsFalse(w.CollectRelic(RelicCatalog.Wheel));
            var before = w.Player.MaxStamina;
            var strap = Claim(w, RelicCatalog.Strap);
            var seed = Claim(w, RelicCatalog.Seed);
            Assert.AreEqual(1, strap.PendingOrder);
            Assert.AreEqual(2, seed.PendingOrder);
            Assert.AreEqual(w.Player.Backpack.CapacityGrams / (1000d * w.Stage.valueDivisor),
                Number(strap.ValueAfter), .000001);
            Assert.AreEqual(before, Number(seed.ValueBefore), .0001);
            Assert.AreEqual(w.Player.MaxStamina, Number(seed.ValueAfter), .0001);
            w.Upgrades.SetLevel("player.maxStamina", 3);
            w.ApplyAllStats();
            var save = SaveSystem.Capture(w, null);
            w.AcknowledgeRelics();
            var loaded = Reload(save);
            Assert.AreEqual(1, loaded.Relics[RelicCatalog.Strap].PendingOrder);
            var original = loaded.Relics[RelicCatalog.Seed];
            Assert.AreEqual(2, original.PendingOrder);
            Assert.AreEqual(before * 1.25f, Number(original.ValueAfter), .0001);
            Assert.AreNotEqual(loaded.Player.MaxStamina, Number(original.ValueAfter));
            Assert.AreEqual(3, Claim(loaded, RelicCatalog.Wheel).PendingOrder);
            loaded.AcknowledgeRelics();
            loaded.AcknowledgeRelics();
            var done = Reload(SaveSystem.Capture(loaded, null));
            Assert.AreEqual(3, done.RelicCount);
            foreach (var r in done.Relics)
            {
                Assert.Zero(r.PendingOrder);
                Assert.IsNull(r.ValueBefore);
                Assert.IsNull(r.ValueAfter);
            }
            Assert.IsFalse(done.CollectRelic(RelicCatalog.Seed));
            Assert.AreEqual(1, Claim(done, RelicCatalog.Compass).PendingOrder);
        }

        [Test]
        public void OldDiscoveriesGetFreshReceiptsAfterEarlierUnreadRewards()
        {
            var w = TestWorlds.New();
            var save = SaveSystem.Capture(w, null);
            // A record written before receipt fields existed.
            save.relics[0] = JsonUtility.FromJson<RelicState>(
                "{\"Id\":0,\"Owned\":true,\"Revealed\":true,\"BuriedX\":545,\"BuriedY\":-132}");
            save.relics[1].Revealed = true;
            save.relics[1].PendingOrder = 1;
            save.relics[1].ValueBefore = "11";
            save.relics[1].ValueAfter = "12";
            save.relics[2].Owned = save.relics[3].Owned = save.relics[4].Owned = true;
            save.relics[2].PendingOrder = save.relics[3].PendingOrder = int.MaxValue;
            save.relics[4].PendingOrder = 2;
            save.relics[4].ValueBefore = "3.5";
            save.relics[4].ValueAfter = "not a stat";
            var loaded = Reload(save);
            Assert.IsTrue(loaded.HasRelic(0));
            Assert.IsTrue(loaded.HasRelic(1));
            Assert.Zero(loaded.Relics[0].PendingOrder);
            Assert.AreEqual(4, loaded.Relics[1].PendingOrder);
            Assert.AreNotEqual("12", loaded.Relics[1].ValueAfter);
            Assert.AreEqual(1, loaded.Relics[4].PendingOrder);
            Assert.IsNull(loaded.Relics[4].ValueBefore);
            Assert.IsNull(loaded.Relics[4].ValueAfter);
            Assert.AreEqual(2, loaded.Relics[2].PendingOrder);
            Assert.AreEqual(3, loaded.Relics[3].PendingOrder);
            Assert.IsFalse(loaded.CollectRelic(1));
        }

        [Test]
        public void SameTickDiscoveriesAndLegacyUnclaimedHeartPayOnceEvenAfterReload()
        {
            var w = TestWorlds.New();
            w.Player.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1000, 150);
            var income = w.SellBackpack(w.Player, w.StageSalePoint).TotalCents;
            Assert.IsTrue(income > 0);
            var balance = w.Wallet.BalanceCents;
            w.Relics[RelicCatalog.Seed].Revealed = true;
            w.Relics[RelicCatalog.Heart].Revealed = true;
            var legacy = SaveSystem.Capture(w, null);
            int credits = 0;
            w.RelicBonusPaid += bonus =>
            {
                ++credits;
                Assert.AreEqual(income, bonus);
            };
            w.Tick(1f / 60f);
            Assert.AreEqual(2, w.RelicCount);
            Assert.AreEqual(1, w.Relics[RelicCatalog.Seed].PendingOrder);
            Assert.AreEqual(2, w.Relics[RelicCatalog.Heart].PendingOrder);
            w.Tick(1f / 60f);
            Assert.AreEqual(1, credits);
            Assert.AreEqual(balance + income, w.Wallet.BalanceCents);
            foreach (var data in new[] { legacy, SaveSystem.Capture(w, null) })
            {
                var loaded = Reload(data);
                Assert.AreEqual(2, loaded.RelicCount);
                Assert.AreEqual(balance + income, loaded.Wallet.BalanceCents);
                Assert.AreEqual(2, loaded.Relics[RelicCatalog.Heart].PendingOrder);
                Assert.AreEqual(income.ToString(CultureInfo.InvariantCulture), loaded.Relics[RelicCatalog.Heart].ValueAfter);
                var again = Reload(SaveSystem.Capture(loaded, null));
                Assert.AreEqual(balance + income, again.Wallet.BalanceCents);
                Assert.IsFalse(again.CollectRelic(RelicCatalog.Heart));
            }
        }

        [Test]
        public void ScalesTrackTheActualContractAndHeartShowsOnlyItsOneTimeCredit()
        {
            var w = TestWorlds.New();
            w.Upgrades.SetLevel("economy.sell", 2);
            var scales = Claim(w, RelicCatalog.Scales);
            Assert.AreEqual("13", scales.ValueBefore);
            Assert.AreEqual("15.6", scales.ValueAfter);
            w.Player.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1000, 150);
            var receipt = w.SellBackpack(w.Player, w.StageSalePoint);
            Assert.Greater((long)receipt.TotalCents, 0);
            var before = w.Wallet.BalanceCents;
            var heart = Claim(w, RelicCatalog.Heart);
            Assert.AreEqual("0", heart.ValueBefore);
            Assert.AreEqual(receipt.TotalCents.ToString(CultureInfo.InvariantCulture), heart.ValueAfter);
            var loaded = Reload(SaveSystem.Capture(w, null));
            Assert.AreEqual(heart.ValueAfter, loaded.Relics[RelicCatalog.Heart].ValueAfter);
            loaded.AcknowledgeRelics();
            Assert.IsFalse(loaded.CollectRelic(RelicCatalog.Heart));
            Assert.AreEqual(before + receipt.TotalCents, loaded.Wallet.BalanceCents);
            Assert.AreEqual(31.2m, loaded.SellMultiplierPermille);
        }

        [Test]
        public void OnlyShowNumbersThatWereApplicableWhenClaimed()
        {
            var w = TestWorlds.New();
            Assert.IsNull(Claim(w, RelicCatalog.Glass).ValueAfter);
            w.Upgrades.SetLevel("player.dynamite", 1);
            var radius = w.DynamiteRadiusMeters;
            var ember = Claim(w, RelicCatalog.Ember);
            Assert.AreEqual(radius, Number(ember.ValueBefore), .0001);
            Assert.AreEqual(w.DynamiteRadiusMeters, Number(ember.ValueAfter), .0001);
            Assert.IsNull(w.Relics[RelicCatalog.Glass].ValueAfter);
            Assert.IsNull(Claim(w, RelicCatalog.Star).ValueAfter);
            var a = DebugWorldTools.SpawnWorker(w, 12, 0);
            var b = DebugWorldTools.SpawnWorker(w, 13, 0);
            b.Backpack.CapacityGrams = a.Backpack.CapacityGrams + 5000;
            var mixed = Claim(w, RelicCatalog.Satchel);
            Assert.IsNull(mixed.ValueBefore);
            Assert.IsNull(mixed.ValueAfter);
        }
    }
}
