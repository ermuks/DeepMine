using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class LobbyPresentationTests
    {
        private static IEnumerator Frame(string name, float delay = .5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return null;
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
        }

        private static Vector2 Balance(GameBootstrap host)
        {
            Text balance = null;
            foreach (Text t in host.Hud.GetComponentsInChildren<Text>())
            {
                if (t.name != "Balance" || t.transform.parent.name != "Controls") continue;
                Assert.IsNull(balance, "exactly one wallet on the current page");
                balance = t;
            }
            Assert.IsNotNull(balance);
            Assert.AreEqual(UiFmt.Money(host.World.Wallet.BalanceCents), balance.text);
            return RectTransformUtility.WorldToScreenPoint(ViewSize.Offscreen ? host.CameraCtl.Cam : null, balance.rectTransform.position);
        }

        private static void CheckCount(GameBootstrap host)
        {
            string count = host.World.Defs.Loc.F("stage.crew_count", UiFmt.Count(host.World.Crew.ActiveCount));
            foreach (Text t in host.Hud.GetComponentsInChildren<Text>())
                if (t.text == count) return;
            Assert.Fail("Missing active worker count " + count);
        }

        [UnityTest]
        public IEnumerator SameMinerAndWalletAcrossLobbyPages()
        {
            bool test = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                var w = host.World;
                var p = w.Player;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                var front = host.Hud.Front;
                // Fund a ten-pack on top of the existing four workers.
                w.Wallet.Earn(10_000_000_000L);
                w.Upgrades.SetLevel("crew.recruit", 1);
                host.CameraCtl.ZoomIndex = 4;
                host.CameraCtl.LookAt(3, 2);
                yield return Frame("surface");
                for (int i = 0; i < 4; i++) DebugWorldTools.SpawnWorker(w, 6, 0);
                w.RequestStageEnd();
                yield return Frame("hub", 1.25f);
                Assert.IsTrue(front.StageHubOpen);
                Assert.IsTrue(host.CameraCtl.HubFramed);
                Vector2 corner = Balance(host);
                CheckCount(host);
                double x = p.Motor.X, y = p.Motor.Y;
                int workers = w.Crew.Count;
                long removed = w.Terrain.TotalCellsRemoved;
                var wallet = w.Wallet.BalanceCents;
                front.StageHubPress(0);
                yield return Frame("skills", .85f);
                Assert.Less(Vector2.Distance(corner, Balance(host)), .5f);
                Assert.IsTrue(front.StageBack());
                yield return Frame("hub-return");
                front.StageHubPress(2);
                yield return Frame("resumes", .8f);
                Assert.IsNotNull(front.DrawTenRect);
                Assert.Less(Vector2.Distance(corner, Balance(host)), .5f);
                CheckCount(host);
                w.Upgrades.SetLevel("crew.slots", 7);
                yield return Frame("hiring", .55f);
                var hire = front.DrawTenRect.GetComponent<Button>();
                Assert.IsTrue(hire.interactable);
                long price=w.DrawCost(0,10);
                hire.onClick.Invoke();
                yield return Frame("hired",3f);
                Assert.IsTrue(front.DrawFinished);
                Assert.AreEqual(10,w.DrawCount);
                Assert.AreEqual(wallet-price,w.Wallet.BalanceCents);
                Assert.IsTrue(front.StageBack());
                yield return null;
                Assert.Greater(w.Crew.Count, workers);
                Assert.Less(w.Wallet.BalanceCents, wallet);
                foreach (var a in w.Crew.Workers) Assert.IsTrue(a.StageHidden, "No second copy left at HQ");
                workers = w.Crew.Count;
                wallet = w.Wallet.BalanceCents;
                CheckCount(host);
                Assert.Less(Vector2.Distance(corner, Balance(host)), .5f);
                Assert.IsTrue(front.StageBack());
                yield return Frame("after-hire");
                CheckCount(host);
                front.StageHubPress(3);
                yield return Frame("title");
                Assert.IsTrue(host.MenuOpen);
                var cast = GameObject.Find("Between shifts").GetComponentsInChildren<CharacterVisualRig>();
                Assert.AreEqual(4, cast.Length);
                Vector3 first = cast[3].transform.position;
                yield return Frame("title-later", 2.25f);
                yield return Frame("title-work", 2.85f);
                if (!DeviceSettings.ReduceMotion) Assert.AreNotEqual(first, cast[3].transform.position);
                host.SetLanguage(Language.English);
                yield return Frame("title-en", .95f);
                Assert.AreSame(w, host.World);
                Assert.AreSame(p, host.World.Player);
                host.SetLanguage(Language.Korean);
                yield return Frame("title-return", .95f);
                host.CloseMainMenu();
                front = host.Hud.Front;
                yield return Frame("returned", .8f);
                Assert.AreSame(p, host.World.Player);
                Assert.AreEqual(workers, w.Crew.Count);
                Assert.AreEqual(removed, w.Terrain.TotalCellsRemoved, "menu pickaxes are decorative");
                Assert.AreEqual(wallet, w.Wallet.BalanceCents);
                Assert.AreEqual(x, p.Motor.X);
                Assert.AreEqual(y, p.Motor.Y);
                Assert.AreEqual(x, host.CameraCtl.FocusX, .01);
                Assert.AreEqual(4, host.CameraCtl.ZoomIndex);
                Assert.Less(Vector2.Distance(corner, Balance(host)), .5f);
                CheckCount(host);
                front.StageHubPress(1);
                yield return StagePlayWait.AfterDeparture(host);
                yield return Frame("depart", 0f);
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
                Assert.IsFalse(host.CameraCtl.HubFramed);
                foreach (var a in w.Crew.Workers) Assert.IsFalse(a.StageHidden);
                Assert.AreSame(p, w.Player);
                DebugWorldTools.Carve(w, 6, -4, 17, -1);
                w.Nav.NodeOfFoot(11, -4, out int nx, out int ny);
                p.Motor.Teleport(w.Nav, nx, ny);
                w.RequestStageEnd();
                float deadline = Time.realtimeSinceStartup + 15;
                while (w.ReturningToPost && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.AreEqual(StagePhase.Hub,w.StagePhase);
                Assert.Zero(w.LoadedBags);
                yield return Frame("underground", 1.4f);
                Assert.AreEqual(-4, p.Motor.Y, .12);
                Assert.AreEqual(p.Motor.X, host.CameraCtl.FocusX, .01);
                Assert.AreEqual(p.Motor.Y + host.CameraCtl.HubRise, host.CameraCtl.FocusY, .01);
                Assert.Less(Vector2.Distance(corner, Balance(host)), .5f);
                Assert.AreSame(p, w.Player);
            }
            finally
            {
                GameBootstrap.TestMode = test;
            }
        }
    }
}
