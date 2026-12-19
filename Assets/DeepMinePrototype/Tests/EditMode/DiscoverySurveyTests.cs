using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class DiscoverySurveyTests
    {
        private static WorkerAgent AddWorker(GameWorld w) =>
            w.Crew.Spawn(w.Recruitment.Generate(++w.Recruitment.Serial, 0, 0), 0);

        // Find a generated sign in a real band. The tests isolate the impact
        // from path following and do not grant the corresponding field result.
        static DigFind Locate(GameWorld w, FindKind kind, int stage, int shallow, int deep)
        {
            w.RestoreStage(stage, false, 540, -shallow * 100, 0);
            w.StartStage();
            for (int depth = shallow; depth <= deep; depth += 2)
            {
                w.Nav.NodeOfFoot(5.4, -depth, out int nx, out int ny);
                w.Player.Motor.Teleport(w.Nav, nx, ny);
                w.TickExploration(1);
                foreach (var f in w.LocalFinds)
                    if (f.Kind == kind) return f;
            }
            Assert.Fail("No generated " + kind);
            return default;
        }

        static StrikeResult Hit(GameWorld w, Agent a, long x, long y)
        {
            var shape = MiningShape.Make(MiningShapeType.Blob, 16, 2, x, y, 0, -1);
            w.PlanExploreStrike(a, shape);
            var result = w.Mining.Strike(shape, a.Gate, a.Backpack,
                new StrikeResult(w.Defs.Materials.Count), committed: true, directPickaxe: a.IsPlayer);
            w.OnStrikeCompleted(a, shape, result);
            return result;
        }

        [Test]
        public void ReadingFossilsDoesNotMoveTheRelicAndDirectionsStillWorkAtTheFloor()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var fossil = Locate(w, FindKind.Fossil, 3, 11, 22);
            Assert.Zero(w.SurveyRadius);
            Assert.Greater(Hit(w, w.Player, fossil.X, fossil.Y).Removed, 0);
            Assert.AreEqual(22, w.SurveyRadius);
            Assert.AreEqual(1, w.Exploration.Fossils);
            w.StageCleared = true;
            foreach (var other in w.Relics) other.BuriedY = other.Y = w.StageFloorCellY - 1;
            Assert.IsFalse(w.RelicBearing(out _, out _, out _));
            var relic = w.Relics[0];
            long x = DMath.CellOfMeters(w.Player.Motor.X);
            long y = DMath.CellOfMeters(w.Player.Motor.Y);
            relic.X = relic.BuriedX = x + 1700;
            relic.Y = relic.BuriedY = y;
            Assert.IsTrue(w.RelicBearing(out int side, out int dy, out int band));
            Assert.AreEqual(1, side);
            Assert.AreEqual(0, dy);
            Assert.AreEqual(3, band);
            Assert.IsFalse(relic.Revealed);
            Assert.IsFalse(w.CollectRelic(0));
            Assert.AreEqual(x + 1700, relic.X);
            w.Player.Motor.X += 10;
            w.Player.Backpack.Clear();
            Assert.IsTrue(w.RelicBearing(out _, out _, out band));
            Assert.AreEqual(1, band);
            Assert.IsFalse(relic.Revealed);
            Hit(w, w.Player, x + 1000, y);
            Assert.IsTrue(relic.Revealed);
            Assert.AreEqual(1, w.Exploration.GuidedReveals);
            Assert.AreEqual(x + 1700, relic.BuriedX);
            Assert.IsFalse(w.RelicBearing(out _, out _, out _));
        }

        [Test]
        public void AForegoneFossilLeavesARecoverableImprintButCannotBeHarvestedTwice()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var f = Locate(w, FindKind.Fossil, 3, 11, 22);
            var worker = AddWorker(w);
            w.Crew.StageBegin(worker);
            w.Terrain.BeginBatch();
            try { w.Terrain.ReplaceCell(f.X, f.Y, w.Defs.Materials.IdOf("Soil")); }
            finally { w.Terrain.EndBatch(); }
            Hit(w, worker, f.X, f.Y);
            Assert.IsFalse(w.Terrain.IsSolid(f.X, f.Y));
            w.TickExploration(1);
            Assert.Zero(w.Exploration.Fossils);
            Assert.Greater(w.Exploration.Traces, 0);
            Assert.Zero(w.SurveyRadius);
            var before = w.CaptureExploration();
            Assert.Greater(Hit(w, w.Player, f.X + 90, f.Y).Removed, 0);
            Assert.AreEqual(1, w.Exploration.Fossils);
            Assert.AreEqual(1, w.Exploration.BrushFinds);
            Assert.IsTrue(before.Patches[0].Trace);
            w.Player.Backpack.Clear();
            Hit(w, w.Player, f.X + 124, f.Y);
            Assert.AreEqual(1, w.Exploration.BrushFinds);
            var loaded = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(loaded, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w, null))));
            Assert.AreEqual(1, loaded.Exploration.Fossils);
            Assert.IsFalse(loaded.Exploration.Patches[0].Trace);
            Assert.AreEqual(22, loaded.SurveyRadius);
        }

        [Test]
        public void OpenSpringsShareStaminaLocallyWithoutRevivingExhaustedWorkers()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var f = Locate(w, FindKind.Spring, 5, 53, 96);
            var a = AddWorker(w);
            var b = AddWorker(w);
            var c = AddWorker(w);
            foreach (var agent in new[] { a, b, c })
            {
                w.Crew.StageBegin(agent);
                agent.Motor.X = f.X * .01;
                agent.Motor.Y = f.Y * .01;
                agent.Stamina = agent.MaxStamina * .25f;
            }
            b.Motor.X += 6;
            c.Stamina = 0;
            Hit(w, w.Player, f.X, f.Y);
            Assert.AreEqual(1, w.Exploration.Springs);
            Assert.AreEqual(1, w.Exploration.Restored);
            Assert.AreEqual(a.MaxStamina * .55f, a.Stamina, .01f);
            Assert.AreEqual(b.MaxStamina * .25f, b.Stamina, .01f);
            Assert.Zero(c.Stamina);
        }

        [Test]
        public void ACrystalCreatesLightOnlyInTheLocalGarden()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var f = Locate(w, FindKind.Crystal, 10, 503, 591);
            Assert.Greater(Hit(w, w.Player, f.X, f.Y).Removed, 0);
            w.Player.Motor.X = f.X * .01;
            w.Player.Motor.Y = f.Y * .01;
            w.TickExploration(1);
            Assert.IsTrue(w.InGlowGarden);
            Assert.AreEqual(1, w.Exploration.Crystals);
            Assert.AreEqual(1, w.Exploration.Gardens);
            Assert.AreEqual(9, w.SurveyRadius);
            w.Player.Motor.X += 5;
            w.TickExploration(1);
            Assert.IsFalse(w.InGlowGarden);
        }
    }
}
