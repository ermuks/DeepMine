using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class RelicRewardPlayTests
    {
        // The first two have long descriptions and locked or conditional effects.
        // Neither rarity nor catalogue ID is the acquisition order.
        private static readonly int[] Order =
        {
            RelicCatalog.Glass, RelicCatalog.Seal, RelicCatalog.Seed, RelicCatalog.Awl,
            RelicCatalog.Strap, RelicCatalog.Heart, RelicCatalog.Hammer, RelicCatalog.Bell,
            RelicCatalog.Lunch, RelicCatalog.Scales, RelicCatalog.Pinwheel, RelicCatalog.Feather,
            RelicCatalog.Star, RelicCatalog.Hook, RelicCatalog.Boots, RelicCatalog.Compass,
            RelicCatalog.Wheel, RelicCatalog.Ember, RelicCatalog.Honey, RelicCatalog.Satchel
        };

        private static IEnumerator Frame(string name, float seconds)
        {
            float until = UiTime.Now + seconds;
            float deadline = Time.realtimeSinceStartup + 12f;
            while (UiTime.Now < until && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.GreaterOrEqual(UiTime.Now, until, "Pickup clock stalled");
            yield return null;
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (name != null && !string.IsNullOrEmpty(folder))
                ViewSize.Capture(Path.Combine(folder, "reward-" + name + ".png"));
        }

        private static void Click(RectTransform rect)
        {
            Assert.NotNull(rect);
            var button = rect.GetComponent<Button>();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), rect.name);
            button.onClick.Invoke();
        }

        private static string Label(string key)
        {
            var obj = GameObject.Find(key);
            Assert.IsNotNull(obj, "Missing " + key);
            var label = obj.GetComponent<Text>();
            Assert.IsTrue(label.isActiveAndEnabled, key);
            Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 2, key);
            if (label.horizontalOverflow == HorizontalWrapMode.Overflow)
                Assert.LessOrEqual(label.preferredWidth, label.rectTransform.rect.width + 2, key);
            return Regex.Replace(label.text, @"<[^>]+>|\s+", "");
        }

        [UnityTest]
        public IEnumerator MarketKeepsItsControlsWhenCrewDiscoversRelic()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0; i<24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                if (host.IsPaused) host.TogglePause();
                yield return Frame(null,1.25f);
                var front = host.Hud.Front;
                Click((RectTransform)GameObject.Find("Open market").transform);
                yield return Frame(null,.25f);
                Assert.IsTrue(front.MarketOpen);
                var w = host.World;
                w.Relics[RelicCatalog.Wheel].Revealed = true;
                w.Tick(1f/60f);
                yield return Frame("market",.42f);
                Assert.IsTrue(front.MarketOpen && front.RelicNoticeVisible);
                var rt = (RectTransform)GameObject.Find("Relic discovery").transform;
                Assert.IsFalse(rt.GetComponent<CanvasGroup>().blocksRaycasts);
                var panel = (RectTransform)GameObject.Find("Market panel").transform;
                Assert.GreaterOrEqual(rt.TransformPoint(rt.rect.min).y, panel.TransformPoint(panel.rect.max).y);
                Click((RectTransform)GameObject.Find("Market close").transform);
                yield return Frame(null,.32f);
                Assert.IsFalse(front.MarketOpen);
                var snapshot = SaveSystem.Capture(w, null);
                host.InitAll(snapshot);
                host.CloseMainMenu();
                yield return Frame(null,.65f);
                Assert.IsTrue(host.World.HasRelic(RelicCatalog.Wheel));
                Assert.IsFalse(host.Hud.Front.RelicNoticeVisible);
            }
            finally { GameBootstrap.TestMode = previous; }
        }

        [UnityTest] public IEnumerator PickupAppearsImmediatelyInField() => Play(1, "single");
        [UnityTest] public IEnumerator OfficePickupSurvivesLanguageChanges() => Play(2, "double");
        [UnityTest] public IEnumerator ReducedMotionBatchIsNotModal() => Play(6, "batch");
        [UnityTest] public IEnumerator FullCollectionAllowsDirectSelection() => Play(20, "full");

        private static IEnumerator Play(int count, string shot)
        {
            bool previous = GameBootstrap.TestMode;
            bool? motion = null;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                Assert.AreNotEqual(SaveSystem.DefaultDirectory, GameBootstrap.ActiveSaveDir);
                motion = DeviceSettings.ReduceMotion;
                DeviceSettings.ReduceMotion = count == 6;
                var host = GameBootstrap.Instance;
                host.SetLanguage(Language.Korean);
                host.CloseMainMenu();
                host.EndTutorial();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                if (count == 1 || count == 6)
                {
                    if (w.StagePhase == StagePhase.Hub) w.StartStage();
                    yield return StagePlayWait.AfterDeparture(host);
                }
                else
                {
                    yield return Frame(null, 1.25f);
                    Assert.IsTrue(front.StageHubOpen);
                }
                Assert.AreEqual(0, w.RelicCount);
                var cash = w.Wallet.BalanceCents;
                for (int i = 0; i < count; ++i)
                {
                    int id = count == 1 ? RelicCatalog.Seed : Order[i];
                    w.Relics[id].Revealed = true;
                    Assert.IsTrue(w.CollectRelic(id));
                    Assert.IsFalse(w.CollectRelic(id));
                }
                yield return null;
                yield return null;
                Assert.IsTrue(front.RelicNoticeVisible);
                Assert.IsFalse(host.MenuOpen || host.IsPaused);
                Assert.AreEqual(cash, w.Wallet.BalanceCents);
                var notice = GameObject.Find("Relic discovery");
                Assert.IsNotNull(notice);
                Assert.IsFalse(notice.GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.IsFalse(notice.GetComponent<CanvasGroup>().interactable);
                Assert.IsNotNull(notice.GetComponentInChildren<RelicLight>());
                Assert.AreEqual(count,w.RelicCount);
                if (count > 1) StringAssert.Contains("×" + count, Label("RelicNoticeTitle"));
                yield return Frame(shot,.32f);
                Assert.IsTrue(front.RelicNoticeVisible);
                int last = count == 1 ? RelicCatalog.Seed : Order[count-1];
                Assert.AreEqual(Regex.Replace(RelicCatalog.Effect(last, "ko"), @"\s+", ""),Label("RelicNoticeEffect"));
                if (count == 2)
                {
                    host.SetLanguage(Language.English);
                    // Language changes rebuild the office, including its ledger hit box.
                    float deadline = Time.realtimeSinceStartup + 10f;
                    do
                    {
                        yield return null;
                        front = host.Hud.Front;
                    }
                    while ((!front.StageHubOpen || front.StageFading || front.RelicBookButtonRect == null)
                           && Time.realtimeSinceStartup < deadline);
                    Assert.IsTrue(front.StageHubOpen);
                    Assert.IsFalse(front.StageFading);
                    Assert.IsNotNull(front.RelicBookButtonRect);
                    yield return Frame("office-english",.15f);
                    Assert.AreEqual(2,w.RelicCount);
                }
                Click(front.RelicBookButtonRect);
                yield return Frame(shot+"-book",.3f);
                Assert.IsTrue(front.RelicBookOpen);
                for (int i = 0; i < count; ++i)
                {
                    int id = count == 1 ? RelicCatalog.Seed : Order[i];
                    Click(front.RelicSlotRect(id));
                    Assert.AreEqual(Regex.Replace(RelicCatalog.Name(id,count == 2 ? "en":"ko"),@"\s+",""),Label("RelicName"));
                    Assert.AreEqual(i+1,w.Relics[id].PendingOrder);
                }
                Click(front.RelicCloseRect);
                yield return null;
                host.OpenMainMenu();
                yield return Frame(shot+"-title",.75f);
                Assert.IsTrue(host.MenuOpen);
                Assert.IsFalse(host.Hud.Front.RelicNoticeVisible);
                Assert.IsNull(GameObject.Find("RewardHero"));
                Assert.AreEqual(count,w.RelicCount);
                Assert.AreEqual(cash,w.Wallet.BalanceCents);
                host.CloseMainMenu();
                yield return Frame(null,.4f);
                Assert.IsFalse(host.Hud.Front.RelicNoticeVisible);
            }
            finally
            {
                if (motion.HasValue) DeviceSettings.ReduceMotion = motion.Value;
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
