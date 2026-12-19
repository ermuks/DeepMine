using System.Collections;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class RelicPlayTests
    {
        private static IEnumerator Frame(string name, float seconds = .45f)
        {
            float until = UiTime.Now + seconds;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (UiTime.Now < until && Time.realtimeSinceStartup < deadline) yield return null;
            yield return null;
            Assert.GreaterOrEqual(UiTime.Now, until, "Relic UI clock stalled");
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
        }

        private static void Click(RectTransform rect)
        {
            Assert.IsNotNull(rect, "Missing relic action");
            var button = rect.GetComponent<Button>();
            Assert.IsNotNull(button, rect.name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), rect.name);
            button.onClick.Invoke();
        }

        private static Text VisibleLabel(GameBootstrap host, string name)
        {
            foreach (Text label in host.Hud.GetComponentsInChildren<Text>())
                if (label.name == name && label.isActiveAndEnabled) return label;
            return null;
        }

        private static string Label(GameBootstrap host, string name)
        {
            Text label = VisibleLabel(host, name);
            Assert.IsNotNull(label, "Missing visible label " + name);
            return label.text;
        }

        private static void CheckSelection(GameBootstrap host, int id, string statusKey)
        {
            var loc = host.World.Defs.Loc;
            string language = loc.IsKorean ? "ko" : loc.Current == Language.Japanese ? "ja" : "en";
            Assert.IsTrue(host.Hud.Front.RelicBookOpen);
            Assert.AreEqual(RelicCatalog.Name(id, language), Label(host, "RelicName"));
            Assert.AreEqual(RelicCatalog.Effect(id, language), Label(host, "RelicEffect"));
            Assert.IsTrue(loc.Has(statusKey), statusKey);
            Assert.AreEqual(loc.T(statusKey), Label(host, "RelicStatus"));
            var site = host.World.Relics[id];
            if (site.Revealed)
            {
                string depth = (-site.Y / 100d).ToString("0.##", CultureInfo.InvariantCulture) + UiFmt.Nb + "m";
                Assert.AreEqual(loc.F("relic.depth", depth), Label(host, "RelicDepth"));
            }
            else Assert.IsNull(VisibleLabel(host, "RelicDepth"));
            if (host.World.HasRelic(id)) Assert.AreEqual(loc.T("relic.active"), Label(host, "RelicActive"));
            else Assert.IsNull(VisibleLabel(host, "RelicActive"));
        }

        // Keep other randomly placed finds outside the pick's search area. The
        // normal pick still resolves the impact, terrain removal and discovery.
        private static void Strike(GameWorld w, int id)
        {
            var player = w.Player;
            var relic = w.Relics[id];
            Assert.IsFalse(relic.Revealed || relic.Owned);
            long x = DMath.CellOfMeters(player.Motor.X + .45);
            const long y = -1;
            Assert.IsTrue(w.Terrain.IsSolid(x, y));
            foreach (var other in w.Relics)
            {
                if (other == relic || other.Y < -1200) continue;
                other.BuriedY = other.Y = -1500 - other.Id * 100;
            }
            relic.BuriedX = relic.X = x;
            relic.BuriedY = relic.Y = -180;
            long before = player.LifetimeCellsMined;
            player.BeginSwing(w, x, y);
            player.UpdateSwing(w, player.SwingDuration);
            Assert.Greater(player.LifetimeCellsMined, before);
            Assert.IsFalse(w.Terrain.IsSolid(x, y));
            Assert.IsTrue(relic.Revealed);
            Assert.AreNotEqual(relic.BuriedY, relic.Y);
            w.Tick(1f / 60f);
            Assert.IsTrue(w.HasRelic(id));
        }

        private static void CheckSaved(int id)
        {
            SaveData saved = SaveSystem.Read(GameBootstrap.ActiveSaveDir, "slot0");
            Assert.IsNotNull(saved);
            Assert.IsNotNull(saved.relics);
            Assert.IsTrue(System.Array.Exists(saved.relics, r => r.Id == id && r.Revealed && r.Owned));
        }

        [UnityTest]
        public IEnumerator DiscoverWhileMiningThenInspectInBookAndHub()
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
                Assert.AreEqual(Path.Combine(Path.GetTempPath(), "deepmine_playmode_tests"), GameBootstrap.ActiveSaveDir);
                Assert.AreNotEqual(SaveSystem.DefaultDirectory, GameBootstrap.ActiveSaveDir);
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                Assert.AreEqual(20, w.Relics.Length);
                Assert.AreEqual(0, w.RelicCount);
                var player = w.Player;
                float stamina = player.MaxStamina;
                var capacity = player.Backpack.CapacityGrams;
                string staminaChange = string.Format(CultureInfo.InvariantCulture, "{0:0.##}  →  {1:0.##}", stamina, stamina * 1.25f);
                host.CameraCtl.ZoomIndex = 3;
                host.CameraCtl.LookAt(player.Motor.X, player.Motor.Y + .6);
                yield return Frame("relic-buried");
                const int first = RelicCatalog.Seed;
                const int second = RelicCatalog.Strap;
                Strike(w, first);
                yield return Frame("relic-picked", .8f);
                Assert.IsFalse(host.IsPaused);
                Assert.IsFalse(GameObject.Find("Relic discovery").GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.IsTrue(w.HasRelic(first));
                Assert.AreEqual(stamina * 1.25f, player.MaxStamina);
                var loc = w.Defs.Loc;
                string language = loc.IsKorean ? "ko" : loc.Current == Language.Japanese ? "ja" : "en";
                Assert.AreEqual(RelicCatalog.Effect(first, language), Label(host, "RelicNoticeEffect"));
                Assert.AreEqual(staminaChange, Label(host, "RelicNoticeChange"));
                Assert.AreEqual(1, w.RelicCount);

                CheckSaved(first);

                Assert.IsFalse(w.Relics[second].Revealed);
                Click(front.RelicBookButtonRect);
                yield return Frame("relic-book");
                Assert.IsTrue(host.IsPaused);
                CheckSelection(host, first, "relic.owned");
                Assert.AreEqual(staminaChange, Label(host, "RelicChange"));
                double stopped = w.Clock.SimTime;
                for (int id = 0; id < w.Relics.Length; id++)
                {
                    Assert.IsNotNull(front.RelicSlotRect(id), "Missing collection slot " + id);
                    Click(front.RelicSlotRect(id));
                    var effect = VisibleLabel(host, "RelicEffect");
                    Assert.AreEqual(RelicCatalog.Effect(id, language), effect.text);
                    Assert.LessOrEqual(effect.preferredHeight, effect.rectTransform.rect.height + 1f, effect.text);
                }
                yield return Frame("relic-final-bonus");
                CheckSelection(host, RelicCatalog.Heart, "relic.hidden");
                Assert.IsNull(VisibleLabel(host, "RelicChange"));
                Click(front.RelicSlotRect(second));
                yield return Frame("relic-hidden");
                CheckSelection(host, second, "relic.hidden");

                Assert.IsFalse(w.HasRelic(second));
                Assert.AreEqual(capacity, player.Backpack.CapacityGrams);
                Click(front.RelicSlotRect(first));
                yield return Frame("relic-owned");
                CheckSelection(host, first, "relic.owned");

                Assert.AreEqual(stopped, w.Clock.SimTime);
                Click(front.RelicCloseRect);
                yield return null;
                Assert.IsFalse(front.RelicBookOpen || host.IsPaused);

                // A find on the final tick is already in the book when we arrive at the hub.
                w.Relics[second].Y = -237;
                w.Relics[second].Revealed = true;
                w.Tick(1f / 60f);
                var sale = w.Wallet.BalanceCents + w.UnsoldCents;
                w.RequestStageEnd();
                float deadline = Time.realtimeSinceStartup + 15;
                while (w.ReturningToPost && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.AreEqual(sale,w.Wallet.BalanceCents);
                yield return Frame("relic-hub", 1.35f);
                Assert.IsTrue(front.StageHubOpen && !front.StageFading);
                Assert.AreEqual(2, w.RelicCount);
                Assert.IsTrue(w.Relics[second].Revealed && w.HasRelic(second));
                Click(front.RelicBookButtonRect);
                yield return null;
                Click(front.RelicSlotRect(second));
                yield return Frame("relic-recovered");
                CheckSelection(host, second, "relic.owned");

                Assert.IsTrue(w.HasRelic(first) && w.HasRelic(second));
                Assert.AreEqual(2, w.RelicCount);
                Assert.AreEqual(capacity + capacity * 30 / 100, player.Backpack.CapacityGrams);
                Assert.AreEqual("2 kg  →  2.6 kg", Label(host, "RelicChange"));
                CheckSaved(second);
                Assert.IsTrue(front.StageBack());
                yield return null;
                Assert.IsTrue(front.StageHubOpen && !front.RelicBookOpen);
                Click(front.StageHubRect(1));
                yield return StagePlayWait.AfterDeparture(host);
                yield return Frame("relic-next-shift", 0f);
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
                Assert.AreSame(player, w.Player);


                Assert.AreEqual(2, w.RelicCount);
                Assert.AreEqual(stamina * 1.25f, player.MaxStamina);
                Assert.AreEqual(capacity + capacity * 30 / 100, player.Backpack.CapacityGrams);

                // One non-blocking notification covers all five finds.
                Assert.Zero(w.Crew.Count);
                foreach (int id in new[] { RelicCatalog.Honey, RelicCatalog.Seal, RelicCatalog.Ember, RelicCatalog.Glass, RelicCatalog.Lunch })
                    w.Relics[id].Revealed = true;
                yield return Frame("relic-batch");
                Assert.AreEqual(7, w.RelicCount);
                Assert.IsFalse(host.IsPaused);
                StringAssert.Contains("×5", Label(host, "RelicNoticeTitle"));
                string waitingForCrew = Label(host, "RelicNoticeChange");
                // Collected passives with an unmet requirement must not claim to be active.
                Click(front.RelicBookButtonRect);
                Assert.IsTrue(host.IsPaused);
                Assert.IsFalse(w.AutoDynamiteUnlocked);
                Click(front.RelicSlotRect(RelicCatalog.Seal));
                CheckSelection(host, RelicCatalog.Seal, "relic.owned");
                foreach (int id in new[] { RelicCatalog.Honey, RelicCatalog.Ember, RelicCatalog.Glass, RelicCatalog.Lunch })
                {
                    Click(front.RelicSlotRect(id));
                    Assert.IsTrue(w.HasRelic(id));
                    Assert.AreEqual(loc.T("relic.owned"), Label(host, "RelicStatus"));
                    Assert.AreNotEqual(loc.T("relic.active"), Label(host, "RelicActive"));
                    if (id == RelicCatalog.Lunch) Assert.AreEqual(waitingForCrew, Label(host, "RelicActive"));
                    Assert.IsNull(VisibleLabel(host, "RelicChange"));
                }
                yield return Frame("relic-waiting");
                player.Stamina = player.MaxStamina * .1f;
                Click(front.RelicSlotRect(RelicCatalog.Honey));
                CheckSelection(host, RelicCatalog.Honey, "relic.owned");
                Click(front.RelicCloseRect);
                // The Heart credits existing sales on discovery, before opening the book.
                player.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1000, 150);
                var income = w.SellBackpack(player, w.StageSalePoint).TotalCents;
                var cash = w.Wallet.BalanceCents;
                Assert.IsTrue(income > 0);
                w.Relics[RelicCatalog.Heart].Revealed = true;
                w.Tick(1f / 60f);
                Assert.IsTrue(w.HasRelic(RelicCatalog.Heart));
                Assert.AreEqual(cash + income, w.Wallet.BalanceCents);
                w.RequestStageEnd();
                yield return Frame("heart-hub", 1.35f);
                Click(front.RelicBookButtonRect);
                Click(front.RelicSlotRect(RelicCatalog.Heart));
                yield return Frame("heart-paid");
                Assert.AreEqual(cash + income, w.Wallet.BalanceCents);
                Assert.AreEqual("+" + UiFmt.Money(income), Label(host, "RelicChange"));
                Click(front.RelicCloseRect);
                yield return Frame("heart-credited");
                Assert.AreEqual("+" + UiFmt.Money(income * 2), Label(host, "ShiftIncome"));
                Assert.AreEqual(UiFmt.Money(w.Wallet.BalanceCents), Label(host, "Balance"));
            }
            finally
            {
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
