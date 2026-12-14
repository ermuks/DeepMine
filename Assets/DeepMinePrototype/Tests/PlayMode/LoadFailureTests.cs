using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    /// <summary>
    /// A save that can not be applied must never be replaced by the fresh game started in its place (C01): the files are
    /// copied aside, slot0 and its backup keep their bytes through any number of saves, and only a deliberate restart
    /// writes slot0 again. Runs in the test save folder only.
    /// </summary>
    public class LoadFailureTests
    {
        [UnityTest]
        public IEnumerator UnloadableSaveIsKeptAndNeverOverwritten()
        {
            GameBootstrap.TestMode = true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 10; i++)
            {
                yield return null;
            }
            GameBootstrap host = GameBootstrap.Instance;
            string dir = GameBootstrap.ActiveSaveDir;
            StringAssert.Contains("deepmine_playmode_tests", dir, "the test writes only to the test save folder");
            Directory.CreateDirectory(dir);
            foreach (string f in Directory.GetFiles(dir, "slot0*"))
            {
                File.Delete(f);
            }
            // A real save with a newer version number: it reads fine, and Apply refuses it.
            SaveData poison = SaveSystem.Capture(host.World, new SettingsSave());
            poison.version = SaveData.CurrentVersion + 1;
            string main = SaveSystem.SlotPath(dir, "slot0");
            File.WriteAllText(main, JsonUtility.ToJson(poison));
            File.WriteAllText(main + ".bak", JsonUtility.ToJson(poison));
            byte[] mainBytes = File.ReadAllBytes(main);
            byte[] bakBytes = File.ReadAllBytes(main + ".bak");
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Save apply failed"));
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("slot0 could not be loaded"));
            host.LoadGame();
            yield return null;
            host.SaveGame(true);
            host.SaveGame(false);
            host.SaveGame(true);
            yield return null;
            CollectionAssert.AreEqual(mainBytes, File.ReadAllBytes(main), "slot0 keeps its bytes");
            CollectionAssert.AreEqual(bakBytes, File.ReadAllBytes(main + ".bak"), "slot0.bak keeps its bytes");
            string[] copies = Directory.GetFiles(dir, "slot0.unreadable-*.json");
            Assert.AreEqual(1, copies.Length, "one copy of the unreadable save");
            CollectionAssert.AreEqual(mainBytes, File.ReadAllBytes(copies[0]), "the copy is the unreadable save");
            Assert.IsTrue(File.Exists(copies[0] + ".bak"), "its backup is copied too");
            // Starting over is the player's choice: the new game is saved again.
            host.RestartGame();
            yield return null;
            byte[] after = File.ReadAllBytes(main);
            bool same = after.Length == mainBytes.Length;
            for (int i = 0; same && i < after.Length; i++)
            {
                same = after[i] == mainBytes[i];
            }
            Assert.IsFalse(same, "restart writes the new game");
            foreach (string f in Directory.GetFiles(dir, "slot0*"))
            {
                File.Delete(f);
            }
            GameBootstrap.TestMode = false;
        }
    }
}
