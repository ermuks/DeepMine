using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>The startup save prefetch must hand Awake exactly what a direct read gives, and only for the file it read.</summary>
    public class SavePrefetchTests
    {
        private static string NewDir(string name)
        {
            string dir = Path.Combine(Path.GetTempPath(), "deepmine_prefetch_tests", name + "_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static GameWorld SavedWorld(string dir)
        {
            GameWorld w = TestWorlds.New(777);
            DebugWorldTools.BuildTestMine(w, 9.0, 2, false);
            DebugWorldTools.SpawnWorker(w, 12.0, -6.0);
            DebugWorldTools.SpawnWorker(w, 14.0, -6.0);
            TestWorlds.Run(w, 3f);
            SaveSystem.WriteAtomic(dir, "slot0", SaveSystem.Capture(w, new SettingsSave()));
            return w;
        }

        [Test]
        public void PrefetchedSaveEqualsDirectRead()
        {
            string dir = NewDir("same");
            SavedWorld(dir);
            SaveSystem.DiscardPrefetch();
            SaveData direct = SaveSystem.Read(dir, "slot0");
            Assert.IsNotNull(direct);
            SaveSystem.PrefetchUsed = false;
            SaveSystem.BeginPrefetch(SaveSystem.SlotPath(dir, "slot0"));
            SaveData pre = SaveSystem.Read(dir, "slot0");
            Assert.IsTrue(SaveSystem.PrefetchUsed, "the prefetched result was used");
            Assert.IsNotNull(pre);
            Assert.AreEqual(JsonUtility.ToJson(direct), JsonUtility.ToJson(pre), "same data as a direct read");
        }

        [Test]
        public void PrefetchOfAnotherFileIsNotUsed()
        {
            string a = NewDir("a");
            string b = NewDir("b");
            SavedWorld(a);
            SavedWorld(b);
            SaveSystem.DiscardPrefetch();
            SaveSystem.PrefetchUsed = false;
            SaveSystem.BeginPrefetch(SaveSystem.SlotPath(a, "slot0"));
            SaveData fromB = SaveSystem.Read(b, "slot0");
            Assert.IsFalse(SaveSystem.PrefetchUsed, "a prefetch of another file is ignored");
            Assert.IsNotNull(fromB);
            SaveSystem.DiscardPrefetch();
        }

        [Test]
        public void MissingMainFileFallsBackToBackupLikeRead()
        {
            string dir = NewDir("bak");
            SavedWorld(dir);
            string main = SaveSystem.SlotPath(dir, "slot0");
            File.Move(main, main + ".bak");
            SaveSystem.DiscardPrefetch();
            SaveData direct = SaveSystem.Read(dir, "slot0");
            Assert.IsNotNull(direct, "direct read uses .bak");
            SaveSystem.PrefetchUsed = false;
            SaveSystem.BeginPrefetch(main);
            SaveData pre = SaveSystem.Read(dir, "slot0");
            Assert.IsTrue(SaveSystem.PrefetchUsed);
            Assert.AreEqual(JsonUtility.ToJson(direct), JsonUtility.ToJson(pre));
        }
    }
}
