using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class UpgradePacePlayTests
    {
        private static IEnumerator Frame(string name, float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            yield return null;
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir, name + ".png"));
        }

        private static void Press(RectTransform target)
        {
            Assert.IsNotNull(target, "The expected screen control is missing");
            var button = target.GetComponent<Button>();
            Assert.IsNotNull(button, target.name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), target.name);
            button.onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator BuyAutoMiningThenRunAndPauseAtTenTimesSpeed()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                var w = host.World;
                var front = host.Hud.Front;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return Frame("locked", .6f);
                Assert.IsNull(GameObject.Find("AutoMiningTimer"));
                Assert.IsNull(GameObject.Find("AutoMiningValue"));
                w.Wallet.Earn(25000000L);
                w.RequestStageEnd();
                yield return Frame("camp", 1.4f);
                front.StageHubPress(0);
                yield return Frame("early", .5f);
                Assert.IsTrue(front.SkillWebOpen);
                foreach (PlayerPage page in System.Enum.GetValues(typeof(PlayerPage)))
                    Assert.IsNotNull(front.TrainingPageRect(page), page.ToString());
                Press(front.TrainingPageRect(PlayerPage.Backpack));
                yield return Frame("backpack", .7f);
                var nodes = PlayerTraining.Nodes(PlayerPage.Backpack);
                Assert.AreEqual(PlayerSkill.Stamina, nodes[0].Skill);
                Assert.AreEqual(30, nodes.Length);

                IEnumerator Buy(PlayerNode n)
                {
                    Assert.IsTrue(w.TrainingOpen(n), n.Id);
                    Press(front.TrainingNodeRect(n));
                    yield return new WaitForSecondsRealtime(.2f);
                    var before = w.Wallet.BalanceCents;
                    var income = w.Wallet.LifetimeEarnedCents;
                    long price = w.TrainingCost(n);
                    Assert.Greater(price, 0, n.Id);
                    Press(front.TrainingBuyRect);
                    yield return new WaitForSecondsRealtime(.4f);
                    Assert.AreEqual(before - price + (w.Wallet.LifetimeEarnedCents - income), w.Wallet.BalanceCents, n.Id);
                    Assert.AreEqual(n.Level, w.TrainingLevel(n.Skill));
                }

                yield return Buy(nodes[0]);
                yield return Buy(nodes[1]);
                Assert.IsFalse(w.TrainingOpen(nodes[3]));
                Assert.AreSame(nodes[2], w.TrainingMissing(nodes[3]));
                yield return Frame("paired-wait", 0);
                yield return Buy(nodes[2]);
                Assert.IsTrue(w.TrainingOpen(nodes[3]));
                yield return Buy(nodes[3]);
                Assert.AreEqual(PlayerSkill.Dynamite, nodes[4].Skill);
                Press(front.TrainingNodeRect(nodes[4]));
                yield return Frame("unlock", .5f);
                var card = GameObject.Find("Training card");
                Assert.IsNotNull(card);
                var texts = card.GetComponentsInChildren<Text>();
                var effect = System.Array.Find(texts, t => t.name == "Training description");
                var numeric = System.Array.Find(texts, t => t.name == "Training effect");
                Assert.IsNotNull(effect);
                Assert.IsNotNull(numeric);
                StringAssert.Contains("60", effect.text);
                StringAssert.Contains(GameWorld.AutoMiningChargeHits.ToString(), effect.text);
                StringAssert.Contains("18", numeric.text);
                var loc = w.Defs.Loc;
                var originalLanguage = loc.Current;
                var originalText = effect.text;
                try
                {
                    foreach (Language language in System.Enum.GetValues(typeof(Language)))
                    {
                        loc.Current = language;
                        effect.text = loc.F("fx.player.dynamite", "");
                        Assert.LessOrEqual(effect.preferredWidth, effect.rectTransform.rect.width + .5f, effect.text);
                    }
                }
                finally
                {
                    effect.text = originalText;
                    loc.Current = originalLanguage;
                }
                for (int index = 4; index < nodes.Length; index++)
                {
                    var n = nodes[index];
                    yield return Buy(n);
                    if (n.Skill != PlayerSkill.Dynamite) continue;
                    Assert.IsTrue(w.AutoDynamiteUnlocked);
                    yield return Frame(n.Level == 1 ? "branches" :
                        n.Level == 2 ? "player.dynamiteRadius" : "player.dynamiteInterval", .2f);
                    if (n.Level == 3) break;
                }
                Assert.AreEqual(1, w.Upgrades.Level("player.dynamiteRadius"));
                Assert.AreEqual(1, w.Upgrades.Level("player.dynamiteInterval"));
                Assert.AreEqual(.50f, w.DynamiteRadiusMeters);
                Assert.AreEqual(15f, w.DynamiteIntervalSeconds);
                for (int i = 0; i < 2 && front.SkillWebOpen; i++) front.StageBack();
                yield return null;
                Assert.IsFalse(front.SkillWebOpen);
                w.Upgrades.SetLevel("economy.speed", 9);
                front.StageHubPress(1);
                yield return StagePlayWait.AfterDeparture(host);
                yield return Frame("timer", .3f);
                Assert.IsNull(GameObject.Find("AutoMiningTimer"));
                GameObject timer = GameObject.Find("AutoMiningValue");
                Assert.IsNotNull(timer);
                Assert.IsNull(timer.GetComponent<Button>());
                Assert.IsFalse(timer.GetComponent<Text>().raycastTarget);
                Assert.Zero(w.AutoMiningTimeLeft);
                Assert.Zero(w.AutoMiningCharge);
                // Charge by completing real hand strikes. Clear this hand-mined
                // cargo before checking the automatic payouts in isolation.
                for (int i=0; i<GameWorld.AutoMiningChargeHits; i++)
                {
                    int x = 40 + i;
                    w.Nav.NodeOfFoot(x, 0, out int nx, out int ny);
                    w.Player.Motor.Teleport(w.Nav,nx,ny);
                    w.Player.BeginSwing(w, 100*x, -1);
                    w.Player.UpdateSwing(w,w.Player.SwingDuration);
                    w.SellBackpack(w.Player, w.StageSalePoint);
                }
                Assert.AreEqual(GameWorld.AutoMiningWindowSeconds, w.AutoMiningTimeLeft);
                int autoReceipts = 0;
                w.AutoMiningPaid += (x,y,sale) => { if (sale.TotalCents > 0) ++autoReceipts; };
                var earned = w.Wallet.LifetimeEarnedCents;
                long handCells = w.Player.LifetimeCellsMined;
                host.SetSpeed(10);
                float start = Time.realtimeSinceStartup;
                while (w.DynamiteBlasts < 2 && Time.realtimeSinceStartup - start < 14) yield return null;
                Assert.AreEqual(10f, host.SpeedMultiplier);
                Assert.GreaterOrEqual(w.DynamiteBlasts, 2, $"bag={w.Player.Backpack.Fill01}, seconds={w.Clock.SimTime}, left={w.DynamiteRemainingSeconds}");
                Assert.Greater(w.Player.LifetimeCellsMined, handCells);
                Assert.Greater(autoReceipts, 0);
                host.TogglePause();
                Assert.IsTrue(w.Player.Backpack.IsEmpty);
                Assert.IsTrue(w.Wallet.LifetimeEarnedCents>earned);
                float activity = w.AutoMiningTimeLeft;
                float remaining = w.DynamiteRemainingSeconds;
                yield return Frame("paused", .4f);
                Assert.AreEqual(remaining, w.DynamiteRemainingSeconds);
                Assert.AreEqual(activity, w.AutoMiningTimeLeft);
                host.TogglePause();
                start=Time.realtimeSinceStartup;
                while((w.AutoMiningTimeLeft>0 || w.Dynamites.Count>0) && Time.realtimeSinceStartup-start<14) yield return null;
                Assert.Zero(w.AutoMiningTimeLeft);
                Assert.IsEmpty(w.Dynamites);
                int stopped=w.Player.Throws;
                Assert.AreEqual(4, stopped, "The 15-second upgrade includes its last use at 60s");
                int stoppedReceipts = autoReceipts;
                yield return Frame("idle",2.2f);
                Assert.AreEqual(stopped,w.Player.Throws);
                Assert.AreEqual(stoppedReceipts, autoReceipts);
                Assert.Zero(w.AutoMiningCharge);
                Assert.AreEqual(host.Hud.Front.StageHubOpen,false);
                w.RequestStageEnd();
                yield return Frame("finished", 1.3f);
                Assert.IsNull(GameObject.Find("AutoMiningTimer"));
                Assert.IsNull(GameObject.Find("AutoMiningValue"));
                Assert.AreEqual(0, w.Dynamites.Count);
            }
            finally
            {
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
