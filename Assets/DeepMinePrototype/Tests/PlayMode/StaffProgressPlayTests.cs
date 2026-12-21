using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class StaffProgressPlayTests
    {
        private static void Press(string name)
        {
            var button = GameObject.Find(name).GetComponent<Button>();
            Assert.IsTrue(button.IsInteractable(), name);
            button.onClick.Invoke();
        }

        private static void Capture(string name)
        {
            string path = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(path)) ViewSize.Capture(Path.Combine(path, name + ".png"));
        }

        private static float Width(string name) => GameObject.Find(name).GetComponent<RectTransform>().rect.width;
        private static string Read(string name) => GameObject.Find(name).GetComponent<Text>().text;

        [UnityTest]
        public IEnumerator GradeIsCumulativeWhileXpRollsOverAndPreviewDoesNotSpendFood()
        {
            bool previous = GameBootstrap.TestMode;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                var w = host.World;
                var front = host.Hud.Front;
                float limit = Time.realtimeSinceStartup + 10;
                while ((!front.StageHubOpen || front.StageFading) && Time.realtimeSinceStartup < limit) yield return null;
                yield return null;
                Press("Manage crew");
                yield return new WaitForSecondsRealtime(.75f);
                Assert.IsNull(GameObject.Find("Staff previous"));
                Assert.IsNull(GameObject.Find("Staff next"));
                var art = GameObject.Find("Food action art").GetComponent<Image>();
                Assert.AreSame(MineArt.DrawItem(0), art.sprite);
                Assert.AreEqual(Color.white, art.color);
                Assert.AreEqual("사원", Read("Staff title"));
                Assert.AreEqual("0 / 10", Read("Staff grade"));
                Assert.AreEqual("0 / 100 XP", Read("Staff xp"));
                Assert.Zero(Width("XP earned"));
                Assert.Zero(Width("Grade earned"));
                Press("Staff food");
                yield return null;
                Assert.IsNotNull(art.sprite);
                Assert.Less(art.rectTransform.localScale.x, 0);
                Assert.AreEqual(.5f,art.rectTransform.pivot.x,"Back arrow must mirror about the center of its slot");
                Assert.IsNull(GameObject.Find("Food amount"), "No quantity controls for empty stock");
                Capture("staff-food-empty");
                Press("Staff food back");

                var worker = front.SelectedStaff;
                Assert.IsTrue(w.AddSupply(0, 4));
                Assert.IsTrue(w.FeedWorker(worker, 0, 3));
                Press("Staff food");
                yield return new WaitForSecondsRealtime(.25f);
                Assert.AreEqual(75, worker.StarXp);
                Assert.AreEqual(1, w.SupplyCount(0));
                Assert.AreEqual(.75f, Width("XP earned") / Width("XP track"), .005f);
                Assert.AreEqual(Width("XP track"), Width("XP preview"));
                Assert.Zero(Width("Grade earned"));
                Assert.AreEqual(.1f, Width("Grade preview") / Width("Grade track"), .005f);
                Capture("staff-grade-preview");

                Press("Staff feed");
                yield return new WaitForSecondsRealtime(.25f);
                Assert.Zero(w.SupplyCount(0));
                Assert.AreEqual(100, worker.StarXp);
                Assert.AreEqual("1 / 10", Read("Staff grade"));
                Assert.AreEqual("0 / 100 XP", Read("Staff xp"));
                Assert.AreEqual(.1f, Width("Grade earned") / Width("Grade track"), .005f);
                Assert.Zero(Width("XP earned"));
                Assert.Zero(Width("Grade preview"));
                StringAssert.Contains("+25 XP",Read("Staff food preview"));
                Capture("staff-grade-earned");
            }
            finally { GameBootstrap.TestMode = previous; }
        }
    }
}
