using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmWebRun &lt;outDir&gt;: the upgrade web in a new game, bought node by node. Every click is a state event queued for
    /// a mouse added to the Input System for the run; money is given by function call (the log says where). Pictures and
    /// web_run.txt go to outDir. Run windowless: -batchmode -dmOffscreen 1920x1080 -dmNewGame -dmSaveDir dir.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void WebRunHook()
        {
            string dir = GameBootstrap.Arg("-dmWebRun");
            if (dir == null)
            { return; }
            GameBootstrap boot = Object.FindAnyObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[DeepMine] -dmWebRun: no GameBootstrap in the scene");
                Application.Quit(3);
                return;
            }
            AutomationRunner r = boot.GetComponent<AutomationRunner>();
            if (r == null)
            {
                r = boot.gameObject.AddComponent<AutomationRunner>();
            }
            r.host = boot;
            r.StartCoroutine(r.WebRun(dir));
        }

        /// <summary>Clicks a node of the web; says whether its level went up.</summary>
        private IEnumerator WebBuy(StringBuilder log, GameWorld w, PanelManager panels, string id, bool expect)
        {
            int before = w.Upgrades.Level(id);
            RectTransform rt = panels.WebNodeRect(id);
            if (rt != null)
            {
                yield return UiBClick(rt);
                yield return WaitReal(0.5f);
            }
            int after = w.Upgrades.Level(id);
            Check(log, "a click on " + id + (expect ? " buys a level" : " buys nothing"), (after == before + 1) == expect,
                (rt == null ? "no node; " : "") + before.ToString(CultureInfo.InvariantCulture) + " -> " + after.ToString(CultureInfo.InvariantCulture));
        }

        private IEnumerator WebRun(string outDir)
        {
            Directory.CreateDirectory(outDir);
            while (host.World == null || host.Hud == null || host.CameraCtl == null)
            {
                yield return null;
            }
            host.AutosaveEnabled = false;
            AutomationInput.Isolate("automation");
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            GameWorld w = host.World;
            HudController hud = host.Hud;
            PanelManager panels = hud.Panels;
            StringBuilder log = new StringBuilder();
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            TourCreatePointer();
            log.AppendLine("Upgrade web run. Clicks are injected mouse events; no person looked at these frames (gaze, fatigue: NOT RUN).");
            SetWeather(w, WeatherKind.Clear, 12);
            yield return WaitReal(2.0f);
            yield return UiBOpen(log, "upgrades", PanelId.Skills);
            yield return WaitReal(0.8f);
            Check(log, "the rail opens the web", panels.Open == PanelId.Skills, panels.Open.ToString());
            Check(log, "a new game shows the first node", panels.WebNodeRect("player.range") != null, "");
            Check(log, "what is two steps away is not there yet", panels.WebNodeRect("crew.recruit") == null, "");
            yield return UiBShot(outDir, "w01_new_game");
            log.AppendLine("     Money of a new game: " + w.Wallet.BalanceCents.ToString() + " cents.");
            yield return WebBuy(log, w, panels, "player.range", true);
            Check(log, "the next nodes came", panels.WebNodeRect("player.backpack") != null && panels.WebNodeRect("player.mineRate") != null, "");
            yield return UiBShot(outDir, "w03_after_first");
            int writes = panels.WebWrites;
            yield return WaitReal(1.5f);
            Check(log, "nothing is written while nothing changes", panels.WebWrites == writes, (panels.WebWrites - writes).ToString(CultureInfo.InvariantCulture));
            yield return WebBuy(log, w, panels, "player.backpack", false);
            yield return UiBShot(outDir, "w03b_short_of_money");
            w.Wallet.Earn(60000L);
            log.AppendLine("     600.00 was given by function call.");
            yield return WebBuy(log, w, panels, "player.backpack", true);
            yield return UiBShot(outDir, "w04_after_backpack");
            yield return WebBuy(log, w, panels, "crew.recruit", true);
            yield return UiBShot(outDir, "w05_after_recruit");
            RectTransform tipOn = panels.WebNodeRect("crew.backpack");
            if (tipOn != null)
            {
                yield return MoveTo(DeployPoint(tipOn, 0.5f, 0.5f));
                yield return WaitReal(1.2f);
                yield return UiBShot(outDir, "w06_tooltip");
            }
            w.Wallet.Earn(900000000000L);
            log.AppendLine("     A large sum was given by function call; every node in reach is clicked until none takes a click.");
            UpgradeDef[] defs = w.Defs.Upgrades;
            for (int pass = 0; pass < 6; pass++)
            {
                for (int i = 0; i < defs.Length; i++)
                {
                    RectTransform rt = panels.WebNodeRect(defs[i].id);
                    if (rt == null || w.Upgrades.Level(defs[i].id) > 0 || !w.Upgrades.CanBuy(defs[i]))
                    { continue; }
                    yield return UiBClick(rt);
                }
                yield return WaitReal(0.3f);
                if (pass == 0)
                {
                    yield return UiBShot(outDir, "w07_spreading");
                }
            }
            yield return MoveTo(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.95f));
            yield return WaitReal(0.6f);
            yield return UiBShot(outDir, "w08_rich_surface_depth");
            int shown = 0;
            int owned = 0;
            for (int i = 0; i < defs.Length; i++)
            {
                shown += panels.WebNodeRect(defs[i].id) != null ? 1 : 0;
                owned += w.Upgrades.Level(defs[i].id) > 0 ? 1 : 0;
            }
            log.AppendLine("     At the surface with money to spare: " + owned + " of " + defs.Length + " owned, " + shown + " on show (the rest wait on depth).");
            yield return UiBClose(log);
            log.AppendLine();
            log.AppendLine("Result: " + checksPassed + " passed, " + checksFailed + " failed.");
            File.WriteAllText(Path.Combine(outDir, "web_run.txt"), log.ToString());
            yield return null;
            Application.Quit(checksFailed == 0 ? 0 : 4);
        }
    }
}
