// Only presentation-independent game sources are compiled. Unity's JSON and
// profiling entry points are unavailable in a console, so adapt only those.
using System;
using System.Text.Json;

namespace UnityEngine
{
    internal static class JsonUtility
    {
        // SaveData only persists fields. Ignore derived properties such as
        // placement, resolution, inventory fractions or converted prices.
        static readonly JsonSerializerOptions Options = new() { IncludeFields = true, IgnoreReadOnlyProperties = true };
        public static T FromJson<T>(string text) => JsonSerializer.Deserialize<T>(text, Options);
        public static string ToJson<T>(T data) => JsonSerializer.Serialize(data, Options);
    }
    internal static class Application
    {
        // Console trials branch from in-memory captures only.
        public static string persistentDataPath => throw new NotSupportedException("Live saves unavailable");
    }
    internal enum RuntimeInitializeLoadType { SubsystemRegistration }
    internal sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType phase) { }
    }
    internal static class Debug
    {
        public static void LogError(string message) => throw new InvalidOperationException(message);
        public static void LogWarning(string message) => Console.Error.WriteLine(message);
    }
}

namespace DeepMine
{
    internal static class GameBootstrap
    {
        public static bool HasArg(string name) => name == "-dmNoSavePrefetch";
        public static string Arg(string name) => null;
    }
    internal enum ProfScope
    {
        NavOpen, NavDerived, PathSubmit, PathField, PathHier, PathEval, PathFlat, JobEvaluate,
        DialogueCompile, SimTerrainIntegrate, SimAgents, SimCrew, SimDirector, SimMagma, SimPaths, SimDialogue,
        SaveFileRead, SaveParse, SaveWait
    }
    internal static class StartupProfiler
    {
        internal readonly struct Scope : IDisposable { public void Dispose() {} }
        public static Scope Measure(ProfScope phase) => default;
        public static void AddTicks(ProfScope phase, long ticks) {}
    }
}
