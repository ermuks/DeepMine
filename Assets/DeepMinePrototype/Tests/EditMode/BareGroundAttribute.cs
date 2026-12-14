using System;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace DeepMine.Tests
{
    /// <summary>The tests of a class (or one test) run in worlds without the climbing frame in open space: see TestWorlds.Bare.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class BareGroundAttribute : Attribute, ITestAction
    {
        public ActionTargets Targets
        {
            get { return ActionTargets.Test; }
        }

        public void BeforeTest(ITest test)
        {
            TestWorlds.Bare = true;
        }

        public void AfterTest(ITest test)
        {
            TestWorlds.Bare = false;
        }
    }
}
