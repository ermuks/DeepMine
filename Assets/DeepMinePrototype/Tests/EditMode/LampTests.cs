using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class LampTests
    {
        static GameWorld LastPost()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(14,true,540,-100000,0);
            Assert.IsTrue(w.CanInstallOilPipe);
            return w;
        }

        [Test]
        public void OnlyInstalledMineCanImprintADugSectionAndNoHiddenCellsAreLoaded()
        {
            var w=LastPost();
            DebugWorldTools.Carve(w,5,-5,5.5,-1);
            DebugWorldTools.Carve(w,4,-3.2,6,-2.8);
            Assert.IsFalse(w.EngraveLamp(500,-300,8));
            Assert.IsTrue(w.InstallOilPipe());
            var earned=w.Wallet.LifetimeEarnedCents;
            var cells=w.Terrain.TotalCellsRemoved;
            var loaded=w.Terrain.LoadedChunkCount;
            Assert.IsFalse(w.EngraveLamp(12000,-7000,8));
            Assert.IsFalse(w.EngraveLamp(500,0,7));
            Assert.AreEqual(loaded,w.Terrain.LoadedChunkCount);
            Assert.IsTrue(w.EngraveLamp(500,-300,8));
            var stamp=w.CaptureMineLamp();
            var bits=Convert.FromBase64String(stamp.stencil);
            Assert.IsTrue(GameWorld.LampBit(bits,20,4));
            Assert.IsTrue(GameWorld.LampBit(bits,12,14));
            Assert.IsFalse(GameWorld.LampBit(bits,12,4));
            Assert.IsFalse(GameWorld.LampBit(bits,36,14));
            Assert.AreEqual(cells,w.Terrain.TotalCellsRemoved);
            Assert.AreEqual(earned,w.Wallet.LifetimeEarnedCents);
            stamp.stencil=null;
            Assert.IsTrue(w.HasLamp);
            Assert.IsTrue(w.EngraveLamp(510,-340,16));
            Assert.AreEqual(16,w.CaptureMineLamp().pitch);
            w.RemoveLamp();
            Assert.IsFalse(w.HasLamp);
            Assert.IsTrue(w.HasOilRecord);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void OriginalYieldAndCutawaySurviveFurtherExcavationAndReload(int pump)
        {
            var w=LastPost();
            w.Exploration.OilSamples=3;
            Assert.IsTrue(w.SelectWell(pump));
            w.Wallet.Earn(1225);
            Assert.IsTrue(w.InstallOilPipe());
            var before=w.CaptureMineLamp();
            Assert.AreEqual(0,before.opened);
            Assert.AreEqual(pump,before.well);
            Assert.AreEqual(w.FirstOilLitres(pump),before.litres);
            DebugWorldTools.Carve(w,4,-5,5,-3);
            Assert.IsTrue(w.EngraveLamp(450,-400,8));
            var stencil=w.CaptureMineLamp().stencil;
            w.Exploration.OilSamples=5;
            w.Wallet.Earn(5678);
            // This 40-column crop samples 2.94m through 6.06m. Clear both edges.
            DebugWorldTools.Carve(w,2.5,-6,7,-2);
            Assert.IsFalse(GameWorld.LampReadable(w.PreviewLamp(450,-400,8)));
            var saved=JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w,null)));
            var copy=TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(copy,saved);
            var restored=copy.CaptureMineLamp();
            Assert.AreEqual(stencil,restored.stencil);
            Assert.AreEqual(before.litres,restored.litres);
            Assert.AreEqual(before.lifetimeIncome,restored.lifetimeIncome);
            Assert.AreNotEqual(restored.litres,copy.FirstOilLitres(pump));
            Assert.IsFalse(GameWorld.LampReadable(copy.PreviewLamp(450,-400,8)));
            Assert.IsFalse(copy.InstallOilPipe());
            copy.NewGame();
            Assert.IsFalse(copy.HasLamp);
            Assert.IsFalse(copy.HasOilRecord);
        }

        [Test]
        public void LegacyOilMineCanChooseANewLampWithoutInventingFirstDraw()
        {
            var w=LastPost();
            w.RestoreStage(14,true,540,-100000,0,true);
            w.RestoreMineLamp(null);
            DebugWorldTools.Carve(w,4,-4,5,-2);
            Assert.IsTrue(w.EngraveLamp(500,-300,8));
            var dto=w.CaptureMineLamp();
            w.RestoreMineLamp(dto);
            Assert.IsTrue(w.HasLamp);
            Assert.IsFalse(w.HasOilRecord);
            dto.stencil=new string('!',dto.stencil.Length);
            w.RestoreMineLamp(dto);
            Assert.IsFalse(w.HasLamp);
            Assert.IsFalse(w.HasOilRecord);
        }
    }
}
