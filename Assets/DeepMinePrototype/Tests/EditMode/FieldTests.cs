using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class FieldTests
    {
        [Test]
        public void SavedPerksAreMigratedOnceWithoutRebuildingSites()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var data=SaveSystem.Capture(w,null);
            long pack=w.Player.Backpack.CapacityGrams;
            data.digProgress=null;
            data.nest=new OldNestSave {
                version=1, pumpLines=1, reserveCuts=true, crosscuts=2,
                rooms=new System.Collections.Generic.List<OldNestSave.Site>{
                    new OldNestSave.Site {Kind=11,HeartIndex=0,Deliveries=5},
                    new OldNestSave.Site {Kind=11,HeartIndex=0,Deliveries=5},
                    new OldNestSave.Site {Kind=11,HeartIndex=1,Deliveries=0},
                    new OldNestSave.Site {Kind=8,Deliveries=3}
                }
            };
            for (int i=0;i<2;i++)
            {
                var fresh=TestWorlds.NewWithoutCaves(611);
                SaveSystem.Apply(fresh,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)));
                Assert.AreEqual(pack + pack/10,fresh.Player.Backpack.CapacityGrams);
                Assert.AreEqual(2,fresh.Crosscuts);
                Assert.IsFalse(fresh.CrosscutArmed);
                Assert.AreEqual(25,fresh.OilLegacyYield);
                Assert.AreEqual(18,fresh.SurveyRadius);
                data=SaveSystem.Capture(fresh,null);
                Assert.IsNull(data.nest);
                Assert.IsNull(data.basinProgress);
            }
        }

        [Test]
        public void FreshMiningCannotEarnLegacyProduction()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            long capacity=w.Player.Backpack.CapacityGrams;
            for (int i=0; i<30; i++)
            {
                w.Player.Backpack.Add(w.Defs.Materials.IdOf("Soil"),1,100);
                w.SellBackpack(w.Player,w.StageSalePoint);
            }
            Assert.Zero(w.OilLegacyYield);
            Assert.Zero(w.SurveyRadius);
            Assert.AreEqual(capacity,w.Player.Backpack.CapacityGrams);
            Assert.Zero(w.Crosscuts);
            Assert.AreEqual(30,w.ColonyHauls);
        }

        [Test]
        public void OilSamplesChangeThePreferredWellWithNoEntryFee()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            for(int i=0;i<=GameWorld.SurveyLimit;i++)
            {
                w.Exploration.OilSamples=i;
                if(i<4)Assert.Greater(w.FirstOilLitres(0),w.FirstOilLitres(1));
                else Assert.Greater(w.FirstOilLitres(1),w.FirstOilLitres(0));
            }
        }
    }
}
