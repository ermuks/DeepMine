using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class GearTests
    {
        private static GameWorld Office(int count)
        {
            var w = TestWorlds.NewWithoutCaves(773);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 5));
            w.Wallet.Earn(200000000);
            for (int i=0; i<count; i++) DebugWorldTools.SpawnWorker(w,6,0,200);
            var save = SaveSystem.Capture(w,null);
            save.workshop.iron = save.workshop.copper = save.workshop.crystal = 200;
            SaveSystem.Apply(w,save);
            Assert.AreEqual(count,w.Crew.Count);
            return w;
        }

        private static void Reload(GameWorld w)
        {
            string json = JsonUtility.ToJson(SaveSystem.Capture(w,null));
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(json));
        }

        [TestCase(StaffGear.Pick)]
        [TestCase(StaffGear.Survey)]
        [TestCase(StaffGear.Cart)]
        public void WorkshopDebitsExactlyTheDisplayedRecipe(StaffGear gear)
        {
            var w = Office(1);
            var worker = w.Crew.Workers[0];
            var remaining = w.Wallet.BalanceCents - w.GearPrice(worker, gear);
            var stock = new int[3];
            for (int i = 0; i < stock.Length; i++)
                stock[i] = w.GearStock(i) - w.GearPart(worker, gear, i);
            Assert.Zero(w.GearPart(worker, gear, -1));
            Assert.Zero(w.GearPart(worker, gear, stock.Length));

            Assert.IsTrue(w.MakeGear(worker, gear));
            Assert.AreEqual(remaining, w.Wallet.BalanceCents);
            for (int i = 0; i < stock.Length; i++)
                Assert.AreEqual(stock[i], w.GearStock(i), $"part {i}");
        }

        private static long FirstCut(StaffGear tool,int plan=0)
        {
            var w = Office(1);
            var a = w.Crew.Workers[0];
            Assert.IsTrue(w.MakeGear(a,tool));
            if (plan>0)
            {
                var save = SaveSystem.Capture(w,null);
                save.workers[0].gear.level[(int)tool-1]=3;
                save.workers[0].gear.minerals=new long[]{w.Defs.Materials.IdOf("CopperOre"),w.Defs.Materials.IdOf("GoldOre")};
                SaveSystem.Apply(w,save);
                a=w.Crew.Workers[0];
                var balance=w.Wallet.BalanceCents;
                for (int i=0;i<plan;i++) Assert.IsTrue(w.CycleGearPlan(a,tool));
                Assert.AreEqual(balance,w.Wallet.BalanceCents);
                Reload(w);
                a=w.Crew.Workers[0];
                Assert.AreEqual(plan,w.GearPlan(a,tool));
            }
            Assert.IsTrue(w.StartDispatch());
            // A gold face 1.6 m away, out of reach from the initial stand.
            // Both runs have the same seed, miner, floor, wall and orders.
            byte soil = w.Defs.Materials.IdOf("Soil"), gold = w.Defs.Materials.IdOf("GoldOre");
            w.Terrain.BeginBatch();
            try
            {
                for (int x=2980; x<3390; ++x)
                for (int y=-230; y<0; ++y)
                {
                    byte material = x>=3360 ? gold : x<3000 && tool==StaffGear.Survey && plan>0
                        ? w.Defs.Materials.IdOf("CopperOre") : soil;
                    if (!w.Terrain.SetCell(x,y,material)) w.Terrain.ReplaceCell(x,y,material);
                }
            }
            finally { w.Terrain.EndBatch(); }
            DebugWorldTools.Carve(w,30,-2,33.6,0);
            w.Nav.NodeOfFoot(32,-2,out int nx,out int ny);
            Assert.IsTrue(w.Nav.IsValidNode(nx,ny));
            a.Motor.Teleport(w.Nav,nx,ny);
            Assert.IsTrue(w.Rights.Allows(a.Gate,gold,3360,-140));
            long cut = -1;
            w.Struck += (agent,shape,r) =>
            {
                if (agent!=a || r.Removed<=0 || cut>=0) return;
                Assert.AreEqual(tool,w.Crew.GearTarget(a));
                if (plan==0) Assert.Greater(r.ByMaterial[tool==StaffGear.Pick ? soil : gold],0);
                cut=shape.CenterX;
                TestContext.WriteLine($"{tool} plan {plan} first cut {cut}, {shape.CenterY}");
            };
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>cut>=0,12),tool.ToString());
            if (plan>0) Assert.AreEqual(1,w.GearMarks(a,tool),"Only the selected hit counts");
            return cut;
        }

        [Test]
        public void IdenticalMinerWalksToGoldOrCutsDownThroughSoil()
        {
            Assert.Less(FirstCut(StaffGear.Pick),3260);
            Assert.GreaterOrEqual(FirstCut(StaffGear.Survey),3360);
        }

        [Test]
        public void MastersCanChooseEitherWallOrSelectTheLessExpensiveOre()
        {
            Assert.Less(FirstCut(StaffGear.Pick,1),3150);
            Assert.Greater(FirstCut(StaffGear.Pick,2),3250);
            Assert.Less(FirstCut(StaffGear.Survey,1),3000);
            Assert.GreaterOrEqual(FirstCut(StaffGear.Survey,2),3360);
        }

        [Test]
        public void MasterCourierRemembersHisPartnerAndCanReturnToAutoForFree()
        {
            var w=Office(3);
            var save=SaveSystem.Capture(w,null);
            save.workers[0].gear=new StaffLoadout { equipped=StaffGear.Cart, level=new[]{0,0,3} };
            SaveSystem.Apply(w,save);
            var a=w.Crew.Workers[0];
            Assert.IsNull(w.GearPartner(a));
            Assert.IsTrue(w.CycleGearPlan(a,StaffGear.Cart));
            Assert.AreSame(w.Crew.Workers[1],w.GearPartner(a));
            Assert.IsTrue(w.StartDispatch());
            Reload(w);
            a=w.Crew.Workers[0];
            Assert.AreSame(w.Crew.Workers[1],w.GearPartner(a));
            Assert.IsTrue(w.CycleGearPlan(a,StaffGear.Cart));
            Assert.AreSame(w.Crew.Workers[2],w.GearPartner(a));
            Assert.IsTrue(w.CycleGearPlan(a,StaffGear.Cart));
            Assert.IsNull(w.GearPartner(a));
        }

        [Test]
        public void EngravingsStayWithTheirOwnerAcrossToolsAndNeverStackOnLoad()
        {
            var w=Office(2);
            var save=SaveSystem.Capture(w,null);
            var kit=save.workers[0].gear=new StaffLoadout {
                level=new[]{3,3,3}, minerals=new long[]{w.Defs.Materials.IdOf("CopperOre"),w.Defs.Materials.IdOf("GoldOre")},
                equipped=StaffGear.Pick
            };
            SaveSystem.Apply(w,save);
            double speed=w.StaffValue(w.Crew.Workers[0],StaffStat.Mining);
            double pack=w.StaffValue(w.Crew.Workers[0],StaffStat.Capacity);
            double otherSpeed=w.Crew.Workers[1].MineRate;
            kit.first=new long[]{1,kit.minerals[0],1};
            kit.second=new long[]{2,kit.minerals[1],2};
            SaveSystem.Apply(w,save);
            Assert.IsTrue(w.EquipGear(w.Crew.Workers[0],StaffGear.None));
            Reload(w); Reload(w);
            var worker=w.Crew.Workers[0];
            Assert.AreEqual(2,w.GearMarks(worker,StaffGear.Cart));
            Assert.AreEqual(speed*1.12,w.StaffValue(worker,StaffStat.Mining),.0001);
            Assert.AreEqual(pack*1.15,w.StaffValue(worker,StaffStat.Capacity),.001);
            Assert.AreEqual(otherSpeed,w.Crew.Workers[1].MineRate,.0001);
        }

        [Test]
        public void LegacyOfficeAndFailedPurchasesKeepOwnershipAndMaterials()
        {
            var w = Office(1);
            var legacy = SaveSystem.Capture(w,null);
            legacy.workers[0].gear=null;
            SaveSystem.Apply(w,legacy);
            var a=w.Crew.Workers[0];
            Assert.AreEqual(StaffGear.None,a.EquippedGear);
            Assert.IsFalse(w.EquipGear(a,StaffGear.Cart));
            Assert.IsTrue(w.MakeGear(a,StaffGear.Pick));
            var before=w.Wallet.BalanceCents;
            int[] stock={w.GearStock(0),w.GearStock(1),w.GearStock(2)};
            Assert.IsFalse(w.MakeGear(a,StaffGear.Pick));
            Assert.AreEqual(before,w.Wallet.BalanceCents);
            for(int i=0;i<3;i++) Assert.AreEqual(stock[i],w.GearStock(i));
            Assert.IsTrue(w.MakeGear(a,StaffGear.Survey));
            Assert.AreEqual(0,w.GearRank(a,StaffGear.Pick));
            Assert.AreEqual(1,w.GearLevel(a,StaffGear.Pick));
            Assert.IsTrue(w.EquipGear(a,StaffGear.Pick));
            Reload(w);
            a=w.Crew.Workers[0];
            Assert.AreEqual(1,w.GearRank(a,StaffGear.Pick));
            Assert.AreEqual(1,w.GearLevel(a,StaffGear.Survey));
        }

        [Test]
        public void PipeAndPersonalFieldWorkAreRequiredBeforeMentorship()
        {
            var w=Office(2);
            w.RestoreStage(w.FinalStageNumber,true,800,-100000,0);
            var gear=StaffGear.Pick;
            Assert.IsTrue(w.MakeGear(w.Crew.Workers[0],gear));
            Assert.IsTrue(w.MakeGear(w.Crew.Workers[1],gear));
            var save=SaveSystem.Capture(w,null);
            var kit=save.workers[0].gear;
            kit.level[0]=2;
            kit.work[0]=1000;
            kit.field[0]=1000;
            SaveSystem.Apply(w,save);
            Assert.IsTrue(w.CanInstallOilPipe);
            Assert.IsFalse(w.MakeGear(w.Crew.Workers[0],gear));
            kit.field[0]=0;
            SaveSystem.Apply(w,save);
            Assert.IsTrue(w.InstallOilPipe());
            Assert.IsFalse(w.MakeGear(w.Crew.Workers[0],gear));
            int need=w.GearNeed(w.Crew.Workers[0],gear);
            int novice=w.GearNeed(w.Crew.Workers[1],gear);
            save=SaveSystem.Capture(w,null);
            save.workers[0].gear.field[0]=need;
            save.workers[0].gear.faces=new long[]{14,15,15,16};
            SaveSystem.Apply(w,save);
            Assert.AreEqual(3,w.GearProof(w.Crew.Workers[0],gear));
            Assert.IsFalse(w.CanMakeGear(w.Crew.Workers[0],gear));
            save.workers[0].gear.faces=new long[]{14,15,16,17};
            SaveSystem.Apply(w,save);
            Assert.IsTrue(w.MakeGear(w.Crew.Workers[0],gear));
            Reload(w);
            Assert.IsTrue(w.OilPipeInstalled);
            Assert.AreEqual(1,w.GearMasters(gear));
            Assert.IsNotEmpty(w.GearMentor(w.Crew.Workers[1],gear));
            Assert.AreEqual(3,w.GearRank(w.Crew.Workers[0],gear));
            Assert.AreEqual(novice/2,w.GearNeed(w.Crew.Workers[1],gear));
            Assert.AreEqual(0,w.GearXP(w.Crew.Workers[1],gear));
        }

        [Test]
        public void LegacyCartBecomesOnePersonalCartWithoutReplacingToolsOrStacking()
        {
            var w=Office(4);
            var people=w.Crew.Workers;
            Assert.IsTrue(w.MakeGear(people[0],StaffGear.Cart));
            Assert.IsTrue(w.MakeGear(people[1],StaffGear.Cart));
            Assert.IsTrue(w.MakeGear(people[2],StaffGear.Pick));
            var save=SaveSystem.Capture(w,null);
            save.workshop.rank=3;
            save.workshop.driver=people[3].Id;
            save.workshop.trips=3;
            SaveSystem.Apply(w,save);
            Assert.AreEqual(0,SaveSystem.Capture(w,null).workshop.rank);
            Reload(w);
            Assert.AreEqual(3,w.CartTrips);
            people=w.Crew.Workers;
            var capacities=people.ConvertAll(a=>a.Backpack.CapacityGrams);
            Assert.IsTrue(w.StartDispatch());
            Assert.AreEqual(3,w.Crew.ActiveCarts);
            Assert.AreEqual(StaffGear.Pick,people[2].EquippedGear);
            Assert.AreEqual(StaffGear.Cart,people[3].EquippedGear);
            int[] ranks={1,1,0,3};
            for (int i=0;i<4;i++)
            {
                Assert.IsFalse(people[i].IsPorter);
                Assert.AreEqual(ranks[i],w.Crew.DriverRank(people[i]));
                Assert.AreEqual(capacities[i]*(1+ranks[i]),people[i].Backpack.CapacityGrams);
            }
        }
    }
}
