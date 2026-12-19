using System.Collections;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    internal static class StagePlayWait
    {
        internal static IEnumerator AfterDeparture(GameBootstrap host)
        {
            // Running starts behind the wipe. A fixed-step capture can take much
            // longer than nine real seconds, so budget in presentation time.
            var front = host.Hud.Front;
            float until = UiTime.Now + 12f;
            float watchdog = Time.realtimeSinceStartup + 90f;
            while ((host.World.StagePhase != StagePhase.Running || front.StageFading)
                && UiTime.Now < until && Time.realtimeSinceStartup < watchdog)
                yield return null;

            Assert.AreEqual(StagePhase.Running, host.World.StagePhase, "Office departure did not start a shift");
            Assert.IsFalse(front.StageFading, "Office departure did not reveal the mine");
            yield return null; // Let the unobscured HUD tick before inspecting it.
        }
    }
}
