using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The game speed only says how many sim steps a frame runs: a step is always the same game time and the same
    /// search work, so the same play gives the same world at x1 and at x10.
    /// </summary>
    public class SpeedIndependenceTests
    {
        private static GameWorld Crew()
        {
            GameWorld w = TestWorlds.New();
            w.Player.Stamina = 0f;
            double x = w.Player.Motor.X + 6.0;
            double y = w.Player.Motor.Y;
            for (int i = 0; i < 40; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, x, y);
                TestWorlds.PlaceAt(w, a, x, y);
            }
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
            return w;
        }

        private static ulong Hash(GameWorld w, out long mined)
        {
            ulong h = 1469598103934665603UL;
            mined = 0;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                h = (h ^ (ulong)System.BitConverter.DoubleToInt64Bits(a.Motor.X)) * 1099511628211UL;
                h = (h ^ (ulong)System.BitConverter.DoubleToInt64Bits(a.Motor.Y)) * 1099511628211UL;
                h = (h ^ (ulong)(int)a.State) * 1099511628211UL;
                h = (h ^ (ulong)a.LifetimeCellsMined) * 1099511628211UL;
                mined += a.LifetimeCellsMined;
            }
            h = (h ^ (ulong)System.BitConverter.DoubleToInt64Bits(w.Clock.SimTime)) * 1099511628211UL;
            return h;
        }

        /// <summary>Frames of `perFrame` steps, with real time passing between them.</summary>
        private static void Play(GameWorld w, int steps, int perFrame, ulong[] marks)
        {
            int done = 0;
            long mined;
            while (done < steps)
            {
                for (int i = 0; i < perFrame && done < steps; i++)
                {
                    w.Tick(GameBootstrap.SimStep);
                    done++;
                    if (done % 300 == 0)
                    {
                        marks[done / 300 - 1] = Hash(w, out mined);
                    }
                }
                if (perFrame > 1)
                {
                    long until = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 5000;
                    while (System.Diagnostics.Stopwatch.GetTimestamp() < until)
                    {
                    }
                }
            }
        }

        [Test]
        public void ACrewDoesTheSameAtSpeedOneAndAtSpeedTen()
        {
            const int Steps = 2700;
            ulong[] one = new ulong[Steps / 300];
            ulong[] ten = new ulong[Steps / 300];
            ulong[] three = new ulong[Steps / 300];
            GameWorld a = Crew();
            Play(a, Steps, 1, one);
            GameWorld b = Crew();
            Play(b, Steps, 10, ten);
            GameWorld c = Crew();
            Play(c, Steps, 3, three);
            long mined;
            Hash(a, out mined);
            Assert.Greater(mined, 0, "the crew mined: the comparison is about work done");
            for (int i = 0; i < one.Length; i++)
            {
                Assert.AreEqual(one[i], ten[i], "x10, after " + (i + 1) * 5 + " game s");
                Assert.AreEqual(one[i], three[i], "x3, after " + (i + 1) * 5 + " game s");
            }
        }

        [Test]
        public void EverySpeedOwesTheSameStepsForTheSameGameTime()
        {
            // Ten game seconds: x1 over 600 frames, x10 over 60 frames, and x1 on a 144 Hz display.
            float[] speed = { 1f, 10f, 1f, 3f };
            double[] frame = { 1.0 / 60.0, 1.0 / 60.0, 1.0 / 144.0, 1.0 / 30.0 };
            for (int k = 0; k < speed.Length; k++)
            {
                double debt = 0.0;
                int steps = 0;
                int frames = (int)System.Math.Round(10.0 / (frame[k] * speed[k]));
                for (int f = 0; f < frames; f++)
                {
                    // Frame times are never exact: two percent either way.
                    debt += frame[k] * speed[k] * (f % 2 == 0 ? 1.02 : 0.98);
                    int n = GameBootstrap.StepsOwed(debt);
                    debt -= n * (double)GameBootstrap.SimStep;
                    steps += n;
                    if (speed[k] == 1f && frame[k] == 1.0 / 60.0)
                    {
                        Assert.AreEqual(1, n, "x1 at 60 Hz: one step every frame");
                    }
                }
                Assert.AreEqual(600, steps, 1, "speed x" + speed[k] + " at " + frame[k] + " s frames");
            }
        }

        [Test]
        public void ABodyIsDrawnBetweenItsLastTwoSteps()
        {
            GameWorld w = Crew();
            WorkerAgent a = w.Crew.Workers[0];
            double x;
            double y;
            try
            {
                RenderView.StepAlpha = 0.5;
                RenderView.RootOf(a, w, out x, out y);
                Assert.AreEqual(a.Motor.X, x, 0.0, "no step yet: where it stands");
                w.Tick(GameBootstrap.SimStep);
                a.Motor.DrawFromX = a.Motor.X - 0.04;
                a.Motor.DrawFromY = a.Motor.Y;
                RenderView.RootOf(a, w, out x, out y);
                Assert.AreEqual(a.Motor.X - 0.02, x, 1e-9, "half way");
                RenderView.StepAlpha = 1.0;
                RenderView.RootOf(a, w, out x, out y);
                Assert.AreEqual(a.Motor.X, x, 0.0, "the last step as it is");
                RenderView.StepAlpha = 0.5;
                a.Motor.DrawFromX = a.Motor.X - 5.0;
                RenderView.RootOf(a, w, out x, out y);
                Assert.AreEqual(a.Motor.X, x, 0.0, "a placement is not drawn as a slide");
            }
            finally
            {
                RenderView.StepAlpha = 1.0;
            }
        }

        [Test]
        public void AStepsSearchWorkDoesNotDependOnRealTime()
        {
            GameWorld w = Crew();
            TestWorlds.Run(w, 2f, GameBootstrap.SimStep);
            Assert.Greater(w.Paths.TotalQueries, 0L, "queries were asked");
            w.Paths.StepBudget = 0;
            Assert.AreEqual(16000, w.Paths.BudgetPerFrame, "tools that tick the world directly keep their plain unit budget");
        }
    }
}
