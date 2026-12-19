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
            Assert.GreaterOrEqual(UiTime.Now, until, "Title animation clock stalled");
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

        private static void Check(FrontEnd front, int id, int index, int count, string lang = "ko")
        {
            Assert.IsTrue(front.RelicRewardOpen);
            Assert.IsNull(GameObject.Find("Switchboard"));
#if UNITY_EDITOR
            Assert.IsFalse(front.MenuAudioOpen);
            Assert.IsFalse(front.MenuAudioButton.gameObject.activeInHierarchy);
#endif
            Assert.AreEqual(index, front.RewardIndex);
            var hero = GameObject.Find("RewardHero").GetComponent<Image>();
            Assert.NotNull(hero.sprite);
            var light = GameObject.Find("Mineral light").GetComponent<Graphic>();
            Assert.IsNotNull(light.canvasRenderer);
            Assert.IsTrue(light.isActiveAndEnabled && !light.raycastTarget);
            Assert.AreSame(UiKit.Ic("relic_" + id), hero.sprite);
            Assert.GreaterOrEqual(hero.rectTransform.rect.width, 192);
            Assert.AreEqual(0f, hero.rectTransform.anchoredPosition.x, .01f);
            Assert.AreEqual(1f, hero.rectTransform.localScale.x, .01f);
            Assert.AreEqual(1f, hero.color.a, .01f);
            if (lang == "ko") Assert.AreEqual("유물획득!", Label("RewardTitle"));
            Assert.AreEqual(RelicCatalog.Name(id, lang).Replace(" ", ""), Label("RewardName"));
            Assert.AreEqual(RelicCatalog.Effect(id, lang).Replace(" ", ""), Label("RewardEffect"));
            if (count > 1) Assert.AreEqual($"{index + 1}/{count}", Label("RewardPosition"));
        }

        private static GameWorld Reload(GameWorld w)
        {
            var data = SaveSystem.Read(GameBootstrap.ActiveSaveDir, "slot0");
            Assert.NotNull(data);
            var loaded = new GameWorld(w.Defs, w.Seed);
            loaded.NewGame();
            SaveSystem.Apply(loaded, data);
            return loaded;
        }

        // Optional deterministic capture of the same live canvas used by players.
        private static IEnumerator Film(FrontEnd front, int count)
        {
            string folder = GameBootstrap.Arg("-dmRewardFilm");
            if (string.IsNullOrEmpty(folder) || (count != 1 && count != 20)) yield break;
            float oldStep = UiTime.FixedStep;
            int fps = Time.captureFramerate;
            try
            {
                Time.captureFramerate = 30;
                UiTime.FixedStep = 1f / 30;
                for (int f=0; f < (count == 1 ? 72 : 158); ++f)
                {
                    if (count == 20)
                    {
                        if (f == 52) Click(front.RewardSlotRect(4));
                        if (f == 88) Click(front.RewardSlotRect(17));
                        if (f == 124) Click(front.RewardSlotRect(0));
                    }
                    yield return null;
                    ViewSize.Capture(Path.Combine(folder, "batch" + count, f.ToString("D3")+".png"));
                }
            }
            finally
            {
                UiTime.FixedStep = oldStep;
                Time.captureFramerate = fps;
            }
        }

        [UnityTest] public IEnumerator AutomaticPickupWaitsForTheTitlePresentation() => Play(1, "single");
        [UnityTest] public IEnumerator TwoClaimsSurviveLanguageChanges() => Play(2, "double");
        [UnityTest] public IEnumerator ReducedMotionBatchCanBeDismissedTogether() => Play(6, "batch");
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
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return Frame(null, .6f);
                Assert.AreEqual(0, w.RelicCount);

                int first = count == 1 ? RelicCatalog.Seed : Order[0];
                if (count == 1)
                {
                    w.Relics[first].Revealed = true;
                    yield return Frame(null, .25f);
                    Assert.IsTrue(w.HasRelic(first));
                    Click(front.RelicBookButtonRect);
                    Click(front.RelicSlotRect(first));
                    Assert.IsTrue(w.HasRelic(first) && front.RelicBookOpen);
                    Assert.IsFalse(front.RelicRewardOpen);
                    Click(front.RelicCloseRect);
                }
                else
                {
                    for (int i = 0; i < count; ++i)
                    {
                        int id = Order[i];
                        w.Relics[id].Revealed = true;
                        w.Tick(1f / 60f);
                        Assert.IsTrue(w.HasRelic(id));
                        Assert.AreEqual(i + 1, w.Relics[id].PendingOrder);
                    }
                }
                yield return null;
                Assert.IsFalse(front.RelicRewardOpen);
                w.RequestStageEnd();
                float deadline = Time.realtimeSinceStartup + 12;
                while ((!front.StageHubOpen || front.StageFading) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(front.StageHubOpen && !front.StageFading);
                Assert.IsFalse(front.RelicRewardOpen);
                var balance = w.Wallet.BalanceCents;
                Click(front.StageHubRect(3));
                var hero = GameObject.Find("RewardHero").GetComponent<Image>();
                float startY = hero.rectTransform.anchoredPosition.y;
                if (count == 1)
                {
                    Assert.Less(hero.rectTransform.localScale.x, .95f);
                    Assert.IsFalse(front.RewardConfirmRect.GetComponent<Button>().IsInteractable());
                    yield return Film(front,count);
                    yield return Frame("entrance", .19f);
                    Assert.Greater(hero.rectTransform.anchoredPosition.y, startY);
                }
                if (count == 20) yield return Film(front,count);
                if (count == 6) Assert.AreEqual(1f, hero.rectTransform.localScale.x, .01f);
                yield return Frame(shot, 1.1f);
                Assert.IsTrue(host.MenuOpen);
                Check(front, first, 0, count);
                if (count == 6) Assert.AreEqual(startY, hero.rectTransform.anchoredPosition.y, .01f);
                if (count == 1)
                {
                    var r = w.Relics[first];
                    Assert.AreEqual("50→62.5", Label("RewardDetail"));
                    var restored = Reload(w).Relics[first];
                    Assert.AreEqual(1, restored.PendingOrder);
                    Assert.AreEqual(r.ValueBefore, restored.ValueBefore);
                    Assert.AreEqual(r.ValueAfter, restored.ValueAfter);
                }
                else
                {
                    for (int i = 0; i < count; ++i) Assert.NotNull(front.RewardSlotRect(i), $"slot {i}");
                    front.MoveReward(1);
                    front.MoveReward(-1);
                    yield return Frame(null, .4f);
                    Check(front, first, 0, count);
                    Click(front.RewardSlotRect(count - 1));
                    yield return Frame(shot + "-last", .4f);
                    Check(front, Order[count - 1], count - 1, count);
                    if (count == 2)
                    {
                        foreach (var language in new[] { Language.English, Language.Japanese, Language.Korean })
                        {
                            host.SetLanguage(language);
                            front = host.Hud.Front;
                            yield return Frame(null, 1f);
                            string lang = language == Language.English ? "en" : language == Language.Japanese ? "ja" : "ko";
                            Click(front.RewardSlotRect(1));
                            yield return Frame("double-" + lang, .4f);
                            Check(front, Order[1], 1, count, lang);
                        }
                    }
                }
#if UNITY_EDITOR
                if (count == 20) front.RewardInput(true); // Escape also closes the unread items.
                else
#endif
                if (count == 6) front.AcknowledgeRewards();
                else Click(front.RewardConfirmRect);
                yield return Frame(null, .45f);
                Assert.IsTrue(host.MenuOpen && !front.RelicRewardOpen);
                Assert.NotNull(GameObject.Find("Switchboard"));
                Assert.AreEqual(balance, w.Wallet.BalanceCents);
                Assert.AreEqual(count, w.RelicCount);
                foreach (var r in w.Relics) Assert.Zero(r.PendingOrder);
                if (count == 1 || count == 20)
                {
                    var restored = Reload(w);
                    Assert.AreEqual(count, restored.RelicCount);
                    foreach (var r in restored.Relics) Assert.Zero(r.PendingOrder);
                }
                host.CloseMainMenu();
                yield return null;
                host.OpenMainMenu();
                yield return Frame(null, .4f);
                Assert.IsFalse(front.RelicRewardOpen, "Previously acknowledged relics reappeared");
            }
            finally
            {
                if (motion.HasValue) DeviceSettings.ReduceMotion = motion.Value;
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
