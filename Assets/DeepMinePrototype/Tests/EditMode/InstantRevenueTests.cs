using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class InstantRevenueTests
    {
        private static GameWorld ContinuousMine()
        {
            var w = new GameWorld(TestWorlds.Load(), 611, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            return w;
        }

        private static void FreshSurfaceStrike(GameWorld w, int index)
        {
            var p = w.Player;
            int metres = 40 + index;
            TestWorlds.PlaceAt(w, p, metres, 0);
            p.BeginSwing(w, metres * 100, -1);
            p.UpdateSwing(w, p.SwingDuration);
            Assert.Greater(p.LastStrike?.Removed ?? 0, 0, "Direct pick " + index);
            var cells = p.Backpack.TotalCells;
            Assert.Greater(cells, 0);
            Assert.AreEqual(cells, TestWorlds.DepositAtPost(w).CellsSold);
            // Keep the original throw origin without advancing the burst clock.
            TestWorlds.PlaceAt(w, p, metres, 0);
        }

        [Test]
        public void ContinuousMineRequiresRealPickHitsForEachBurst()
        {
            var w = ContinuousMine();
            TestWorlds.AddEmployee(w);
            w.Upgrades.SetLevel("player.dynamite", 1);
            TestWorlds.Run(w, 30);
            Assert.Zero(w.Player.Throws);
            Assert.Zero(w.AutoMiningCharge);
            Assert.Greater(w.Crew.Workers[0].LifetimeStrikes, 0);
            w.StartStage();
            Impact(w);
            Assert.Zero(w.AutoMiningCharge);
            var p = w.Player;
            TestWorlds.PlaceAt(w, p, 40, 0);
            p.BeginSwing(w, 4000, 74);
            p.UpdateSwing(w, p.SwingDuration);
            Assert.Zero(w.AutoMiningCharge);
            for (int i = 1; i < GameWorld.AutoMiningChargeHits; ++i)
            {
                FreshSurfaceStrike(w, i);
                Assert.AreEqual(i, w.AutoMiningCharge);
                Assert.Zero(w.AutoMiningTimeLeft);
            }
            FreshSurfaceStrike(w, GameWorld.AutoMiningChargeHits);
            Assert.AreEqual(60f, w.AutoMiningTimeLeft);
            Assert.Zero(w.AutoMiningCharge);
            TestWorlds.Run(w, 4f);
            FreshSurfaceStrike(w, GameWorld.AutoMiningChargeHits + 1);
            Assert.AreEqual(56f, w.AutoMiningTimeLeft, .05f);
            Assert.Zero(w.AutoMiningCharge, "Active shots cannot bank another burst");
            TestWorlds.Run(w, 60f);
            Assert.AreEqual(3, p.Throws);
            Assert.Zero(w.AutoMiningTimeLeft);
            TestWorlds.Run(w, 30f);
            Assert.AreEqual(3, p.Throws);
            Assert.Zero(w.AutoMiningCharge);
        }

        [Test]
        public void ShorteningTheIntervalInTheOfficeCannotBankMultipleThrows()
        {
            var w = ContinuousMine();
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.StartStage();
            for (int i = 0; i < GameWorld.AutoMiningChargeHits; ++i) FreshSurfaceStrike(w, i);
            TestWorlds.Run(w, 13);
            Assert.Zero(w.Player.Throws);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 2));
            w.Upgrades.SetLevel("player.dynamiteInterval", int.MaxValue);
            Assert.Less(w.DynamiteIntervalSeconds, 6.5f);
            w.StartStage();
            w.Tick(1f / 60f);
            Assert.AreEqual(1, w.Player.Throws);
            Assert.AreEqual(w.DynamiteIntervalSeconds, w.DynamiteRemainingSeconds, .05f);
        }

        [Test]
        public void OfficeAndReloadPreserveChargeAndNeverRenewTheTimer()
        {
            GameWorld Reload(GameWorld original)
            {
                var loaded = ContinuousMine();
                var save = SaveSystem.Capture(original, new SettingsSave());
                SaveSystem.Apply(loaded, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)));
                return loaded;
            }
            var w = ContinuousMine();
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.StartStage();
            FreshSurfaceStrike(w, 0);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 2));
            w = Reload(w);
            Assert.AreEqual(1, w.AutoMiningCharge);
            Assert.Zero(w.AutoMiningTimeLeft);
            w.StartStage();
            for (int i = 1; i < GameWorld.AutoMiningChargeHits; ++i) FreshSurfaceStrike(w, i);
            TestWorlds.Run(w, 7);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 2));
            float active = w.AutoMiningTimeLeft, wait = w.DynamiteRemainingSeconds;
            Assert.AreEqual(53, active, .05f);
            w = Reload(w);
            TestWorlds.Run(w, 70);
            Assert.Zero(w.Player.Throws);
            Assert.AreEqual(active, w.AutoMiningTimeLeft, .01);
            Assert.AreEqual(wait, w.DynamiteRemainingSeconds, .01);
            w.StartStage();
            TestWorlds.Run(w, wait + .1f);
            Assert.AreEqual(1, w.Player.Throws);
        }

        static void Impact(GameWorld w)
        {
            w.Dynamites.Add(new Dynamite { Thrower=w.Player, Resting=true, Fuse=0, X=9.505, Y=-1.505 });
            w.Tick(1f/60);
        }

        [TestCase(0)]
        [TestCase(7)]
        public void PaysExactlyTheRemovedMaterialsOnlyOnce(int radius)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var p=w.Player;
            TestWorlds.PlaceAt(w,p,12,0);
            w.Upgrades.SetLevel("player.dynamite",1);
            w.Upgrades.SetLevel("player.dynamiteRadius",radius);
            w.Upgrades.SetLevel("economy.sell",2);
            var pack=p.Backpack;
            byte soil=w.Defs.Materials.IdOf("Soil");
            pack.Add(soil,17,w.Defs.Materials.Get(soil).MassGrams);
            var bagValue=w.Sales.Quote(pack,w.SellMultiplierPermille);
            long grams=pack.MassGrams, sales=w.Sales.SalesCount, cells=p.LifetimeCellsMined;
            var ordinary=(long[])pack.Counts.Clone();
            var balance=w.Wallet.BalanceCents;
            var earned=w.Wallet.LifetimeEarnedCents;
            int receipts=0, visits=0, hauls=w.ColonyHauls;
            SaleReceipt paid=null;
            w.AutoMiningPaid+=(x,y,r)=>{paid=r;receipts++;};
            w.Sold+=(a,r,f)=>visits++;
            Impact(w);
            Assert.NotNull(paid);
            Assert.AreEqual(1,receipts);
            Assert.Zero(visits);
            Assert.AreEqual(hauls,w.ColonyHauls);
            Assert.AreEqual(sales,w.Sales.SalesCount);
            Assert.Greater(paid.CellsSold,0);
            Assert.AreEqual(p.LifetimeCellsMined-cells,paid.CellsSold);
            long quote=0;
            foreach(var pair in paid.Lines)
                quote+=(long)SaleService.PriceOf(w.Defs.Materials.Get(pair.Key),pair.Value,w.SellMultiplierPermille);
            Assert.Greater(quote,0);
            Assert.AreEqual(quote,(long)paid.TotalCents);
            Assert.AreEqual(quote,(long)(w.Wallet.BalanceCents-balance));
            Assert.AreEqual(quote,(long)(w.Wallet.LifetimeEarnedCents-earned));
            Assert.AreEqual(paid.TotalCents,w.StageEarnedCents);
            Assert.AreEqual(paid.TotalCents.ToString(),SaveSystem.Capture(w,new SettingsSave()).pendingHeartSales);
            Assert.AreEqual(grams,pack.MassGrams);
            CollectionAssert.AreEqual(ordinary,pack.Counts);
            Impact(w);
            Assert.AreEqual(1,receipts,"A second pass over empty space has no proceeds");
            Assert.AreEqual(bagValue,w.SellBackpack(p,w.StageSalePoint).TotalCents);
            Assert.AreEqual(balance+quote+bagValue,w.Wallet.BalanceCents);
            Assert.AreEqual(1,visits);
        }

        [TestCase(1f/60f)]
        [TestCase(1f/30f)]
        public void EvenSuccessfulHandMiningCannotReopenAnExpiredWindow(float step)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite",1);
            for(int n=0;n<Mathf.RoundToInt(75f/step);++n)w.Tick(step);
            Assert.AreEqual(3,w.Player.Throws);
            Assert.AreEqual(3,w.DynamiteBlasts);
            Assert.Zero(w.AutoMiningTimeLeft);
            var income=w.Wallet.LifetimeEarnedCents;
            var p=w.Player;
            p.Motor.Facing=-1;
            TestWorlds.PlaceAt(w,p,11,0);
            p.BeginSwing(w,1100,74);
            p.UpdateSwing(w,p.SwingDuration);
            TestWorlds.Run(w,125);
            Assert.AreEqual(3,p.Throws);
            Assert.AreEqual(income,w.Wallet.LifetimeEarnedCents);
            Assert.Zero(w.AutoMiningTimeLeft);
            p.BeginSwing(w,1100,-1);
            p.UpdateSwing(w,p.SwingDuration);
            Assert.Greater(p.Backpack.TotalCells,0);
            Assert.Zero(w.AutoMiningTimeLeft);
            TestWorlds.Run(w,60);
            Assert.AreEqual(3,p.Throws);
        }

        [Test]
        public void AutomaticMiningSkipsASealedPocketButNeverDisarmsACommittedAction()
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, 36, -326, 45, -322);
            var p = w.Player;
            TestWorlds.PlaceAt(w, p, 40, -326);
            w.Upgrades.SetLevel("player.dynamite", 1);
            for (int x = 3800; x < 4200; ++x)
                w.Terrain.ReplaceCell(x, -32611, w.Generator.MagmaMaterial);
            Assert.Zero(w.Magma.ActiveCount);
            float period = w.DynamiteIntervalSeconds;
            TestWorlds.Run(w, period + 1);
            Assert.Zero(p.Throws);
            Assert.Zero(w.DynamiteBlasts);
            Assert.Zero(w.Magma.ActiveCount);
            Assert.AreEqual(59f - period, w.AutoMiningTimeLeft, .05);
            TestWorlds.PlaceAt(w, p, 43.5, -326);
            TestWorlds.Run(w, period);
            Assert.AreEqual(1, p.Throws);
            w.Dynamites.Add(new Dynamite { Thrower = p, Resting = true, Fuse = 0, X = 40, Y = -326 });
            w.Tick(1f/60);
            Assert.Greater(w.Magma.ActiveCount, 0);
        }

        [Test]
        public void NeitherAHandStrikeNorASaleCanExtendTheWindow()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite",1);
            TestWorlds.Run(w,15f);
            float remaining=w.DynamiteRemainingSeconds;
            var p=w.Player;
            byte soil = w.Defs.Materials.IdOf("Soil");
            p.Backpack.Add(soil, 2, w.Defs.Materials.Get(soil).MassGrams);
            p.BeginSwing(w,540,-1);
            p.UpdateSwing(w,p.SwingDuration);
            Assert.AreEqual(45f,w.AutoMiningTimeLeft,.03f);
            Assert.AreEqual(remaining,w.DynamiteRemainingSeconds,.001);
            TestWorlds.Run(w,4);
            Assert.AreEqual(1,p.Throws);
            var left=w.AutoMiningTimeLeft;
            Assert.IsTrue(p.LastStrike.InstantPaid);
            Assert.AreEqual(2,w.SellBackpack(p,w.StageSalePoint).CellsSold);
            Assert.AreEqual(left,w.AutoMiningTimeLeft);
            TestWorlds.Run(w,60);
            Assert.AreEqual(3,p.Throws);
            Assert.Zero(w.AutoMiningTimeLeft);
        }

        [Test]
        public void UpgradesDoNotRestartTheWindowAndFinalImpactCanFinish()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            TestWorlds.Run(w,61);
            w.Upgrades.SetLevel("player.dynamite",1);
            w.Upgrades.SetLevel("player.dynamiteInterval",int.MaxValue);
            Assert.Zero(w.AutoMiningTimeLeft);
            TestWorlds.Run(w,65);
            Assert.Zero(w.Player.Throws);
            w.RequestStageEnd();
            TestWorlds.Run(w,.2f);
            w.StartStage();
            Assert.AreEqual(60f,w.AutoMiningTimeLeft);
            TestWorlds.Run(w,60f);
            Assert.Zero(w.AutoMiningTimeLeft);
            int cap=(int)(60/w.DynamiteIntervalSeconds);
            Assert.AreEqual(cap,w.Player.Throws);
            TestWorlds.Run(w,65);
            Assert.AreEqual(cap,w.DynamiteBlasts);
            Assert.AreEqual(cap,w.Player.Throws);
        }

        [Test]
        public void BlockedReadyUseIsDiscardedAtExpiryAndNextTripStartsFresh()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite",1);
            var p=w.Player;
            TestWorlds.PlaceAt(w,p,12,0);
            // Crew keeps the shift open after the player runs out of stamina.
            // Unlike cargo, stamina stays depleted for the entire window.
            var miner=DebugWorldTools.SpawnWorker(w,6,0);
            w.Crew.StageBegin(miner);
            miner.Stamina=miner.MaxStamina=100000;
            p.Stamina=0;
            TestWorlds.Run(w,70);
            Assert.Zero(w.AutoMiningTimeLeft);
            Assert.Zero(p.Throws);
            Assert.AreEqual(StagePhase.Running,w.StagePhase);
            p.Stamina=p.MaxStamina;
            TestWorlds.Run(w,20);
            Assert.Zero(p.Throws);
            w.RequestStageEnd();
            TestWorlds.Run(w,.2f);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            var copy=TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(copy,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w,new SettingsSave()))));
            Assert.Zero(copy.AutoMiningTimeLeft);
            copy.StartStage();
            Assert.AreEqual(60,copy.AutoMiningTimeLeft);
            Assert.AreEqual(copy.DynamiteIntervalSeconds,copy.DynamiteRemainingSeconds);
        }
    }
}
