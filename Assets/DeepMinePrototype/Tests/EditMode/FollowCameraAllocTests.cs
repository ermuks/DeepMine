using NUnit.Framework;
using UnityEngine.Profiling;

namespace DeepMine.Tests
{
    public class FollowCameraAllocTests
    {
        private static int GcSamples(System.Action action)
        {
            Recorder rec = Recorder.Get("GC.Alloc");
            rec.enabled = false;
            rec.FilterToCurrentThread();
            rec.enabled = true;
            try
            {
                action();
            }
            finally
            {
                rec.enabled = false;
                rec.CollectFromAllThreads();
            }
            return rec.sampleBlockCount;
        }

        private static object sink;

        /// <summary>
        /// 20,000 camera frames (walking both ways, a jump, a fall, a zoom step, peek, a panel, coming back to the miner,
        /// with and without reduced motion) make no GC.Alloc sample. The same counter does see one small object, so a
        /// zero is a measurement and not a counter that is switched off (ledger D11 F-5).
        /// </summary>
        [Test]
        public void SteppingTheCameraAllocatesNothing()
        {
            FollowCamera cam = new FollowCamera();
            FollowCameraInput i = new FollowCameraInput();
            i.ViewWidth = 9.6;
            i.ViewHeight = 5.4;
            i.HalfBody = 0.6;
            i.HalfWidth = 0.2;
            i.Damping = 8.0;
            i.Facing = 1;
            i.CampMinX = -2.0;
            i.CampMaxX = 6.0;
            System.Action run = () =>
            {
                for (int f = 0; f < 20000; f++)
                {
                    int phase = (f / 500) % 8;
                    i.ReduceMotion = f >= 16000;
                    i.Airborne = phase == 2 || phase == 5;
                    i.FullJump = phase == 2;
                    i.DownSpeed = phase == 5 ? (f % 500) * 0.02 : 0.0;
                    i.HasLanding = phase == 2;
                    i.X += phase < 4 ? 0.0185 : -0.0185;
                    i.FootY += phase == 5 ? -0.01 : 0.0;
                    i.Peek = phase == 6 ? 1.0 : 0.0;
                    i.CoveredRight = phase == 7 ? 5.76 : 0.0;
                    i.ViewWidth = phase == 3 ? 6.4 : 9.6;
                    i.ViewHeight = phase == 3 ? 3.6 : 5.4;
                    if (f % 4000 == 0)
                    {
                        cam.Reacquire(i.X + 5.0, i.FootY, in i);
                    }
                    cam.Step(in i, 1f / 60f);
                }
            };
            // Once to get everything compiled, then the measured run.
            run();
            int samples = GcSamples(run);
            int control = GcSamples(() => { sink = new byte[64]; });
            Assert.GreaterOrEqual(control, 1, "the counter sees an allocation");
            Assert.AreEqual(0, samples, "GC.Alloc samples in 20,000 camera frames");
            Assert.IsNotNull(sink);
        }
    }
}
