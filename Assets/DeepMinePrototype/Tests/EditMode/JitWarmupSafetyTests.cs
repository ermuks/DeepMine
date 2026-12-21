using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// The JIT warm-up must never compile, off the main thread, a method whose compilation could run a static constructor that
    /// needs the main thread (found by a PlayMode run: URP's Blitter initializer creates a MaterialPropertyBlock).
    /// </summary>
    public class JitWarmupSafetyTests
    {
        [Test]
        public void MethodsTouchingBlitterStaticsAreRejected()
        {
            Type blitter = Type.GetType("UnityEngine.Rendering.Blitter, Unity.RenderPipelines.Core.Runtime");
            Assert.IsNotNull(blitter, "URP core is loaded");
            JitSafety safety = new JitSafety();
            int checkedCount = 0;
            foreach (MethodInfo m in blitter.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                // Every Blitter method, including the RasterCommandBuffer / UnsafeCommandBuffer wrappers that read no statics:
                // compiling any of them runs Blitter's initializer (new MaterialPropertyBlock) on the compiling thread.
                if (m.ContainsGenericParameters)
                { continue; }
                Assert.IsFalse(safety.IsSafeToCompile(m), m.ToString());
                checkedCount++;
            }
            Assert.Greater(checkedCount, 0);
        }

        [Test]
        public void PureCodeIsAccepted()
        {
            JitSafety safety = new JitSafety();
            Assert.IsTrue(safety.IsSafeToCompile(typeof(DMath).GetMethod("PackXY", new[] { typeof(int), typeof(int) })), "no statics");
            Assert.IsTrue(safety.IsSafeToCompile(typeof(Vector3).GetProperty("zero").GetGetMethod()), "Vector3's initializer only builds structs");
            Assert.IsTrue(safety.IsSafeToCompile(typeof(JobEvaluator).GetMethod("AnglesFor")), "a static readonly float[] initializer is pure");
        }

        [Test]
        public void InitializersCallingNativeCodeAreNotPure()
        {
            // Shader.PropertyToID is a native call: a beforefieldinit type initialised with it is not provably safe.
            Type ids = Type.GetType("UnityEngine.Rendering.Blitter+BlitShaderIDs, Unity.RenderPipelines.Core.Runtime");
            Assert.IsNotNull(ids);
            JitSafety safety = new JitSafety();
            Assert.IsFalse(safety.IsTypeSafe(ids));
            Assert.IsTrue(safety.IsTypeSafe(typeof(Vector3)));
            Assert.IsTrue(safety.IsTypeSafe(typeof(string)), "base class library");
        }

        [Test]
        public void StartupProfileResolvesEveryGameMethod()
        {
            // Unity package methods can differ between Editor and Player builds.
            var game = Array.FindAll(JitWarmupList.Methods,
                entry => entry.StartsWith("DeepMine.Runtime|", StringComparison.Ordinal));
            Assert.IsNotEmpty(game);
            JitWarmup.Resolve(game, out int missing);
            Assert.Zero(missing, "Stale game method in startup profile");
        }

        [Test]
        public void WarmupListResolvesAndEveryMethodIsClassified()
        {
            int missing;
            List<MethodBase> methods = JitWarmup.Resolve(JitWarmupList.Methods, out missing);
            Assert.Greater(methods.Count, 1000);
            var strikeMethods = JitWarmup.ResolveFirstStrike(out int missingStrike);
            Assert.Zero(missingStrike, "Stale method in first-strike warm-up");
            Assert.IsTrue(strikeMethods.Exists(m => m.DeclaringType == typeof(MiningService) && m.Name == "Strike"));
            methods.AddRange(strikeMethods);
            JitSafety safety = new JitSafety();
            int safe = 0;
            for (int i = 0; i < methods.Count; i++)
            {
                if (safety.IsSafeToCompile(methods[i]))
                {
                    safe++;
                }
            }
            Debug.Log("[DeepMine] JIT warm-up list: " + methods.Count + " methods, " + safe + " safe to compile off the main thread, " + missing + " not found");
            // The analysis memoises results: classifying in the opposite order with a fresh instance must agree exactly.
            JitSafety reverse = new JitSafety();
            for (int i = methods.Count - 1; i >= 0; i--)
            {
                Assert.AreEqual(safety.IsSafeToCompile(methods[i]), reverse.IsSafeToCompile(methods[i]), methods[i].DeclaringType + "." + methods[i].Name);
            }
            Assert.Greater(safe, 0);
            Assert.Less(safe, methods.Count, "something in the list touches main-thread-only initializers and must be left out");
        }
    }
}
