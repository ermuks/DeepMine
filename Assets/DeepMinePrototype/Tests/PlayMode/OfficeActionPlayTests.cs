using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class OfficeActionPlayTests
    {
        private static void Capture(string name)
        {
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
        }

        private static IEnumerator RefreshReport()
        {
            yield return new WaitForSecondsRealtime(.35f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstOfficeEmphasizesOnlyAnAvailableAction()
        {
            bool previous = GameBootstrap.TestMode;
            bool isolated = AutomationInput.Isolated;
            try
            {
                GameBootstrap.TestMode = true;
                AutomationInput.Isolate(nameof(OfficeActionPlayTests));
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                host.EndTutorial();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                float limit = Time.realtimeSinceStartup + 10f;
                while ((!front.StageHubOpen || front.StageFading) && Time.realtimeSinceStartup < limit) yield return null;
                yield return null;
                Assert.IsTrue(front.StageHubOpen && !front.StageFading && w.ContinuousMining && !front.Tutorial.Active);
                Assert.IsFalse(w.CanDraw(0, 1));

                var observe = GameObject.Find("Observe mine").GetComponent<UiButtonFx>().Owner;
                var manage = GameObject.Find("Manage crew").GetComponent<UiButtonFx>().Owner;
                var board = GameObject.Find("Resume board");
                var plate = board.transform.Find("Resume board sign").GetComponentInChildren<Image>(true);
                var resting = plate.sprite;
                var primary = MineArt.ActionFace(null, kind: ButtonKind.Primary);
                Assert.AreNotSame(primary, resting);
                void Check(bool watch = false, bool care = false, bool supply = false)
                {
                    Assert.AreEqual(watch ? ButtonKind.Primary : ButtonKind.Secondary, observe.Kind, "Observe");
                    Assert.AreEqual(care ? ButtonKind.Primary : ButtonKind.Secondary, manage.Kind, "Manage");
                    Assert.AreSame(supply ? primary : resting, plate.sprite, "Supply sign");
                    Assert.IsFalse(plate.raycastTarget);
                    Assert.IsTrue(observe.Interactable && manage.Interactable && board.GetComponent<Button>().IsInteractable());
                }

                Check(watch: true);
                Capture("office-initial");
                host.StartTutorial();
                yield return null;
                yield return null;
                Assert.IsTrue(front.Tutorial.Active);
                Check();
                host.EndTutorial();
                host.TogglePause();
                yield return null;
                yield return null;
                Check();

                // Freeze the mine so that the exact one-cent boundary cannot move during a frame.
                long cost = w.DrawCost(0, 1);
                w.Wallet.Set(cost - 1, 1, 0);
                yield return RefreshReport();
                Check();
                w.Wallet.Earn(1);
                yield return RefreshReport();
                Check(supply: true);
                Capture("office-supply");
                front.StageHubPress(2);
                Assert.IsTrue(front.ResumesOpen);
                Assert.IsTrue(front.StageBack());
                yield return RefreshReport();
                Assert.Zero(w.DrawCount, "Opening the board must not spend money");

                // A previous draw without usable food must not advertise another draw or a dead-end upgrade.
                w.RestoreDraws(new DrawSave { count = 1 });
                w.Wallet.Set(w.DrawCost(0, 1), 1, 0);
                yield return RefreshReport();
                Assert.IsTrue(w.CanDraw(0, 1));
                Check();
                Assert.IsTrue(w.AddSupply(0));
                yield return RefreshReport();
                Check(care: true);
                Capture("office-care");
                var worker = w.Crew.Workers[0];
                Assert.IsTrue(w.FeedWorker(worker, 0));
                yield return RefreshReport();
                Check();
                w.Wallet.Set(w.StaffPrice(worker, StaffStat.Walk), 1, 0);
                yield return RefreshReport();
                Check(care: true);
            }
            finally
            {
                if (!isolated) AutomationInput.Release();
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
