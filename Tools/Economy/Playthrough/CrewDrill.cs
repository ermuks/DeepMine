using System;
using System.IO;
using System.Text.Json;

namespace DeepMine
{
    // A separate, deliberately equipped roster. Never called by the campaign pilot.
    static class CrewDrill
    {
        public static int Measure(GameDefinitions defs, ulong seed, string output)
        {
            Directory.CreateDirectory(output);
            int[] ticks = new int[4];
            for (int i=0; i<ticks.Length; ++i)
            {
                var w = new GameWorld(defs,seed);
                w.Terrain.UseBackgroundThreads = false;
                w.NewGame();
                w.Paths.StepBudget = PathScheduler.GameStepBudget;
                w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
                foreach (var d in defs.Upgrades)
                {
                    if (d.retired || (!d.id.StartsWith("crew.", StringComparison.Ordinal) && d.id != "economy.speed")) continue;
                    w.Upgrades.SetLevel(d.id,w.Upgrades.SaleCap(d));
                }
                if (w.Upgrades.Level("crew.mineRate") != 0 || w.UnlockedSpeed != 10)
                    throw new InvalidOperationException("Unexpected skills in the stress case");
                for (int n=0; n<22; ++n)
                {
                    var resume = w.Recruitment.Generate(++w.Recruitment.Serial, w.Upgrades.Level("crew.talent"), 0);
                    w.Crew.Spawn(resume, 0);
                }
                int from = 600 + 100*i;
                w.RestoreStage(10+i, true, 540, -from * WorldConstants.CellsPerMeter, 0);
                w.StageUnlocked = 11+i;
                w.StartStage();
                if (w.StageDeepMeters != from || w.Crew.Count != 22 || w.Crew.Workers[0].RangeLevel != 20)
                    throw new InvalidOperationException("Incorrect starting crew or depth");
                while (ticks[i] < 600*60 && !w.StageCleared && w.StagePhase == StagePhase.Running)
                {
                    w.Tick(1f/60);
                    ticks[i]++;
                }
                Console.WriteLine($"{from} to {w.StageDeepMeters} m, {ticks[i]} ticks, {ticks[i]/60.0:F2} s, x10 {ticks[i]/600.0:F2} s");
                if (!w.StageCleared || w.StageDeepMeters != from+100 || w.Player.LifetimeStrikes != 0 ||
                    w.DynamiteBlasts != 0 || w.RelicCount != 0)
                    throw new InvalidOperationException("Crew did not reach the target alone");
            }
            using var file = File.Open(Path.Combine(output,"drill.json"),FileMode.CreateNew,FileAccess.Write);
            JsonSerializer.Serialize(file,new {status="passed",total=4,passed=4,failed=0,seed,crew=22,speed=10,ticks});
            return 0;
        }
    }
}
