using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class PartyPlayTests
    {
        private static void Capture(string name)
        {
            var party = GameObject.Find("Favorite party").GetComponent<RectTransform>();
            foreach (var group in party.GetComponent<Canvas>().rootCanvas.GetComponentsInChildren<CanvasGroup>())
            {
                if (group.name != "Bubble" || group.alpha < .05f || !group.GetComponent<Image>().enabled) continue;
                UiKit.CornersIn((RectTransform)group.transform, party, out var min, out var max);
                Assert.IsFalse(party.rect.Overlaps(Rect.MinMaxRect(min.x,min.y,max.x,max.y)), "Speech obscured by " + name);
            }
            var folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrWhiteSpace(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
        }

        private static IEnumerator Settle()
        {
            float until = UiTime.Now + .32f;
            while (UiTime.Now < until) yield return null;
            yield return null;
        }

        private static void Click(string name)
        {
            var target = GameObject.Find(name);
            Assert.IsNotNull(target, name);
            var button = target.GetComponent<Button>();
            Assert.IsTrue(button.IsInteractable());
            Canvas.ForceUpdateCanvases();
            var t = target.GetComponent<RectTransform>();
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var p = new PointerEventData(EventSystem.current)
            { position = RectTransformUtility.WorldToScreenPoint(camera, t.TransformPoint(t.rect.center)) };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(p, hits);
            Assert.IsNotEmpty(hits, name);
            Assert.AreSame(button, hits[0].gameObject.GetComponentInParent<Button>(), name);
            ExecuteEvents.Execute(target, p, ExecuteEvents.pointerClickHandler);
        }

        private static string Label(int row, string field) =>
            GameObject.Find("Party member " + row).transform.Find("Party " + field).GetComponent<Text>().text;

        [UnityTest]
        public IEnumerator TrackOnlySavedFavoritesWhileMining()
        {
            bool previous = GameBootstrap.TestMode;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0; i<24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                Assert.IsNull(GameObject.Find("Favorite party"));
                w.RestoreStage(2, true, 540, -1000, 0);
                w.Upgrades.SetLevel("crew.recruit", 1);
                for (int i=w.Crew.Count; i<13; ++i) DebugWorldTools.SpawnWorker(w, 4+i*.25, 0);
                w.SkipCommute = true;
                int id = w.Crew.Workers[0].Id;
                Assert.IsTrue(w.RenameStaff(w.Crew.Workers[0], "두리"));
                const string longName = "반짝이는광석을사랑하는곡괭이달인";
                Assert.IsTrue(w.RenameStaff(w.Crew.Workers[3], longName));
                for (int i=0; i<13; ++i)
                    if (i != 1) Assert.IsTrue(w.SetStaffFavorite(w.Crew.Workers[i], true));
                var saved = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w, null)));
                Assert.IsTrue(w.SetStaffFavorite(w.Crew.Workers[0], false));
                SaveSystem.Apply(w, saved);
                var first = w.Crew.Get(id);
                Assert.IsTrue(first.Favorite);
                float until = UiTime.Now + 10;
                while ((!front.StageHubOpen || front.StageFading) && UiTime.Now < until) yield return null;
                Assert.IsTrue(front.StageHubOpen && !front.StageFading);
                Assert.IsNull(GameObject.Find("Favorite party"));
                front.StageHubPress(1);
                yield return StagePlayWait.AfterDeparture(host);
                yield return Settle();
                Assert.IsNotNull(GameObject.Find("Favorite party"));
                Assert.AreEqual("두리", Label(1,"name"));
                Assert.AreEqual(w.Crew.Workers[2].Name(w.Defs.Loc.IsKorean), Label(2,"name"));
                var title = GameObject.Find("Party title").GetComponent<Text>();
                StringAssert.EndsWith("12", title.text);
                Assert.LessOrEqual(title.preferredWidth, title.rectTransform.rect.width);
                var third = GameObject.Find("Party member 3");
                var shown = third.transform.Find("Party name").GetComponent<Text>();
                Assert.LessOrEqual(shown.preferredWidth, shown.rectTransform.rect.width);
                Assert.AreEqual(longName, third.GetComponent<UiTip>().Title);
                Assert.IsNotNull(GameObject.Find("Party member 5"));
                Assert.IsNull(GameObject.Find("Party member 6"));

                yield return new WaitForSecondsRealtime(2.4f);
                Capture("party-open");
                Click("Party next");
                yield return null;
                Assert.AreEqual(w.Crew.Workers[7].Name(w.Defs.Loc.IsKorean), Label(2,"name"));
                Click("Party next");
                yield return null;
                Assert.AreEqual(w.Crew.Workers[12].Name(w.Defs.Loc.IsKorean), Label(2,"name"));
                Assert.IsNull(GameObject.Find("Party member 3"));
                Capture("party-page");
                Click("Party toggle");
                yield return null;
                Assert.IsNull(GameObject.Find("Party member 1"));
                Assert.IsNull(GameObject.Find("Party previous"));
                Capture("party-closed");
                Click("Party toggle");
                yield return null;
                Click("Party previous");
                yield return null;
                Click("Party previous");
                yield return null;
                if (!host.IsPaused) host.TogglePause();
                first.Stamina = 1.5f;
                w.Crew.SetState(first, WorkerState.Selling);
                yield return Settle();
                Assert.AreEqual(w.Defs.Loc.T("state.Selling"), Label(1,"status"));
                Assert.AreEqual(UiFmt.Stamina(first.Stamina) + " / " + UiFmt.Stamina(first.MaxStamina), Label(1,"stamina"));
                var bag = first.Backpack;
                Assert.AreEqual(UiFmt.PackKilograms(bag.MassGrams,bag.CapacityGrams) + " / " + UiFmt.PackLimit(bag.CapacityGrams), Label(1,"weight"));
                host.Hud.SetChromeVisible(false);
                yield return null;
                Assert.IsNull(GameObject.Find("Favorite party"));
                host.Hud.SetChromeVisible(true);
                yield return Settle();
                Assert.IsNotNull(GameObject.Find("Favorite party"));
                w.Crew.Dismiss(first);
                yield return Settle();
                Assert.AreEqual(w.Crew.Workers[2].Name(w.Defs.Loc.IsKorean), Label(1,"name"));
                foreach (var a in w.Crew.Workers) if (a.Favorite && !a.Dismissing) w.Crew.Dismiss(a);
                yield return Settle();
                Assert.IsNull(GameObject.Find("Favorite party"));
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = previous; }
        }
    }
}
