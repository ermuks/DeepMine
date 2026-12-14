using System;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace DeepMine.Tests
{
    /// <summary>
    /// The tests of this class (or this test) run on the fixed tables of Fixtures/Spec instead of the game's own data:
    /// they check the rules with the spec's own numbers, which a change of balance must not move.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
    public sealed class SpecDataAttribute : Attribute, ITestAction
    {
        public ActionTargets Targets
        {
            get { return ActionTargets.Test; }
        }

        public void BeforeTest(ITest test)
        {
            TestWorlds.Spec = true;
        }

        public void AfterTest(ITest test)
        {
            TestWorlds.Spec = false;
        }
    }
}
