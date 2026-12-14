using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Runs that play the game rather than pose it:
    ///   -dmFirstRun &lt;outDir&gt; [-dmRunSpeed 1] [-dmRunWorkers 1] [-dmRunExtra 120] [-dmRunRecall] [-dmRunMax 40]
    ///       a new mine (or the save in -dmSaveDir) played with the orders the mouse gives and no developer money:
    ///       dig, sell, first upgrade, unlock hiring, hire. Writes first_run.txt (when each step happened, what every
    ///       sale paid) and saves at the end.
    ///   -dmInputRun &lt;outDir&gt;   mouse and keyboard events put into the Input System's own queue: they travel the same
    ///       way real device events do from there on (actions, the UI module, the HUD, the world). Writes input_run.txt.
    ///   -dmRecord &lt;outDir&gt; [-dmRecordSeconds 40] [-dmRecordFps 12]   JPG frames of ordinary play for a video.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private static float ArgFloat(string name, float fallback)
        {
            float v;
            return float.TryParse(GameBootstrap.Arg(name) ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private static string T(double seconds)
        {
            int s = (int)Math.Round(seconds);
            return (s / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        private static string Dollars(System.Numerics.BigInteger cents)
        {
            return "$" + ((double)cents / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ first run (-dmFirstRun <outDir>)

        private const string ClickGapText = "0.3";

        private IEnumerator FirstRun(string outDir)
        {
            Directory.CreateDirectory(outDir);
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            float speed = ArgFloat("-dmRunSpeed", 1f);
            int targetWorkers = Mathf.RoundToInt(ArgFloat("-dmRunWorkers", 1f));
            float extra = ArgFloat("-dmRunExtra", 120f);
            float maxMinutes = ArgFloat("-dmRunMax", 40f);
            bool wantRecall = GameBootstrap.HasArg("-dmRunRecall");
            // -dmRunShop: the economy run — buy the cheapest useful affordable thing whenever money comes in, play to -dmRunMax.
            bool shop = GameBootstrap.HasArg("-dmRunShop");
            EconomyProbe econ = new EconomyProbe(w, true);
            double nextShopAt = 0.0;
            double nextEcon = 0.0;
            StringBuilder log = new StringBuilder();
            StringBuilder series = new StringBuilder("sim_s,wallet_cents,earned_cents,crew,player_depth_m,sales\n");
            log.AppendLine("My miner digs one swing per right click (the click is given as the same order the right button gives; at most one click waits behind the swing in progress, clicks at least " + ClickGapText + " s apart).");
            log.AppendLine("First run: orders only (dig, sell, buy, hire), no developer money. Speed x" + speed.ToString("0.#", CultureInfo.InvariantCulture) + (speed > 1.01f ? " (developer speed-up: times below are game seconds, not wall-clock)" : " (game seconds = wall-clock seconds)"));
            log.AppendLine("Start: money " + Dollars(w.Wallet.BalanceCents) + ", earned so far " + Dollars(w.Wallet.LifetimeEarnedCents) + ", crew " + w.Crew.Count + ", game time " + T(w.Clock.SimTime) + ", dev tools used before: " + w.DevToolsUsed);
            log.AppendLine("Prices: first upgrade (dig range) " + Dollars(w.Upgrades.NextCost(w.Defs.GetUpgrade("player.range"))) + ", hiring unlock " + Dollars(w.Upgrades.NextCost(w.Defs.GetUpgrade("crew.recruit"))) + ", first hire " + Dollars(w.CurrentHireCost) + ", instant return " + Dollars(w.Upgrades.NextCost(w.Defs.GetUpgrade("player.recall"))));
            log.AppendLine();
            SetWeather(w, WeatherKind.Clear, 9);
            yield return WaitReal(1.5f);
            yield return GShot(outDir, "start");
            host.SetSpeed(speed);
            double t0 = w.Clock.SimTime;
            float real0 = Time.realtimeSinceStartup;
            bool sawCell = p.LifetimeCellsMined > 0;
            bool sawSale = w.Sales.SalesCount > 0;
            bool sawUpgrade = FrontEnd.StepDone(w, 2);
            bool sawUnlock = FrontEnd.StepDone(w, 3);
            int crewSeen = w.Crew.Count;
            bool sawRecall = p.RecallUnlocked;
            long lastSales = w.Sales.SalesCount;
            System.Numerics.BigInteger lastEarned = w.Wallet.LifetimeEarnedCents;
            double lastSaleAt = t0;
            double goalsAt = -1;
            double nextSeries = t0;
            int dir = 1;
            int clicks = 0;
            int refused = 0;
            double lastFailSeen = p.LastFailTime;
            double lastClickAt = -1;
            const double ClickGap = 0.3;
            // Where the digging is: the miner comes back here after every sale, as a player clicks back into their shaft.
            double workX = Math.Max(p.Motor.X, 5.4);
            double workY = p.Motor.Y;
            long cellsAtOrder = p.LifetimeCellsMined;
            int failsInARow = 0;
            while (true)
            {
                double now = w.Clock.SimTime;
                double t = now - t0;
                if (now >= nextEcon)
                {
                    nextEcon = now + 10.0;
                    econ.Sample(t / 60.0);
                }
                if (shop && sawSale && now >= nextShopAt)
                {
                    nextShopAt = now + 1.0;
                    string bought = ShopCheapest(w, targetWorkers);
                    if (bought != null)
                    {
                        log.AppendLine(T(t) + "  BOUGHT " + bought + ", money left " + Dollars(w.Wallet.BalanceCents) + ", earned in total " + Dollars(w.Wallet.LifetimeEarnedCents) + ", next cheapest " + (econ.LastCheapest ?? "-"));
                        sawUpgrade = sawUpgrade || w.Upgrades.Level("player.range") > 0;
                        sawUnlock = sawUnlock || w.Upgrades.Level("crew.recruit") > 0;
                    }
                }
                if (now >= nextSeries)
                {
                    nextSeries = now + 10.0;
                    series.AppendLine(t.ToString("0", CultureInfo.InvariantCulture) + "," + w.Wallet.BalanceCents + "," + w.Wallet.LifetimeEarnedCents + "," + w.Crew.Count + "," + p.DepthMeters.ToString("0.00", CultureInfo.InvariantCulture) + "," + w.Sales.SalesCount);
                }
                if (!sawCell && p.LifetimeCellsMined > 0)
                {
                    sawCell = true;
                    log.AppendLine(T(t) + "  FIRST CELL MINED");
                }
                if (w.Sales.SalesCount != lastSales)
                {
                    System.Numerics.BigInteger paid = w.Wallet.LifetimeEarnedCents - lastEarned;
                    log.AppendLine(T(t) + "  sale #" + w.Sales.SalesCount + " paid " + Dollars(paid) + " (" + (now - lastSaleAt).ToString("0", CultureInfo.InvariantCulture) + " s since the last sale), money " + Dollars(w.Wallet.BalanceCents) + ", my miner at depth " + p.DepthMeters.ToString("0.0", CultureInfo.InvariantCulture) + " m, crew " + w.Crew.Count);
                    if (!sawSale)
                    {
                        sawSale = true;
                        log.AppendLine(T(t) + "  FIRST SALE");
                        yield return GShot(outDir, "first_sale");
                    }
                    lastSales = w.Sales.SalesCount;
                    lastEarned = w.Wallet.LifetimeEarnedCents;
                    lastSaleAt = now;
                }
                // Shopping, in the order the tutorial asks for it. Each is the same call the window's button makes.
                if (!shop && sawSale && !sawUpgrade && DebugWorldTools.BuyWithChain(w, "player.range"))
                {
                    w.ApplyAllStats();
                    sawUpgrade = true;
                    log.AppendLine(T(t) + "  FIRST UPGRADE bought (dig range), money left " + Dollars(w.Wallet.BalanceCents) + ", earned in total " + Dollars(w.Wallet.LifetimeEarnedCents));
                }
                if (!shop && sawUpgrade && !sawUnlock && DebugWorldTools.BuyWithChain(w, "crew.recruit"))
                {
                    w.ApplyAllStats();
                    sawUnlock = true;
                    log.AppendLine(T(t) + "  HIRING UNLOCKED, money left " + Dollars(w.Wallet.BalanceCents) + ", earned in total " + Dollars(w.Wallet.LifetimeEarnedCents));
                    yield return GShot(outDir, "hiring_unlocked");
                }
                if (!shop && sawUnlock && w.Crew.Count < targetWorkers && w.Recruitment.Pending.Count > 0 && w.Wallet.CanAfford(w.HireCostOf(w.Recruitment.Pending[0])))
                {
                    // The price of this resume (its level counts once the level weight is on), charged as shown or not at all.
                    long cost = w.HireCostOf(w.Recruitment.Pending[0]);
                    WorkerAgent hired = w.Hire(w.Recruitment.Pending[0], null, cost);
                    if (hired != null)
                    {
                        log.AppendLine(T(t) + "  HIRE #" + w.Crew.Count + " for " + Dollars(cost) + ", money left " + Dollars(w.Wallet.BalanceCents) + ", earned in total " + Dollars(w.Wallet.LifetimeEarnedCents));
                        if (crewSeen == 0)
                        {
                            yield return GShot(outDir, "first_hire");
                        }
                        crewSeen = w.Crew.Count;
                    }
                }
                if (wantRecall && !sawRecall && w.Crew.Count >= targetWorkers && DebugWorldTools.BuyWithChain(w, "player.recall"))
                {
                    w.ApplyAllStats();
                    sawRecall = true;
                    log.AppendLine(T(t) + "  INSTANT RETURN bought, money left " + Dollars(w.Wallet.BalanceCents) + ", earned in total " + Dollars(w.Wallet.LifetimeEarnedCents));
                }
                bool goals = sawSale && sawUpgrade && sawUnlock && w.Crew.Count >= targetWorkers && (!wantRecall || sawRecall);
                if (goals && goalsAt < 0)
                {
                    goalsAt = now;
                    log.AppendLine(T(t) + "  goals reached; watching " + extra.ToString("0", CultureInfo.InvariantCulture) + " s more");
                }
                if ((!shop && goalsAt >= 0 && now - goalsAt >= extra) || t > maxMinutes * 60.0)
                { break; }
                // My miner, played as with the mouse: one right click on the ground per swing (at most one click ahead of
                // the swing in progress, and never faster than a person clicks), a right click on the camp when the
                // backpack is full, then back to where the digging was.
                bool full = p.Backpack.MassGrams > 0 && (p.Backpack.FreeGrams < w.Defs.Materials.LightestMassGrams || p.Backpack.Fill01 >= 0.9f || (p.LastStrike != null && p.LastStrike.CapacityBlocked > 0));
                bool selling = p.UnloadTimer > 0f || (p.Current != null && p.Current.Type == PlayerCommandType.Sell) || (p.Queue.Count > 0 && p.Queue[0].Type == PlayerCommandType.Sell);
                if (p.LastFailTime != lastFailSeen)
                {
                    // An order failed (too hard, no way to reach it): try the other side, and after a few a step along.
                    lastFailSeen = p.LastFailTime;
                    refused++;
                    failsInARow++;
                    dir = -dir;
                    if (failsInARow % 4 == 0)
                    {
                        workX += 0.6 * dir;
                    }
                }
                if (full)
                {
                    if (!selling && now - lastClickAt >= ClickGap)
                    {
                        p.IssueSell(w, w.Facilities.HQ);
                        lastClickAt = now;
                    }
                }
                else if (!selling && p.PendingCount < 2 && now - lastClickAt >= ClickGap)
                {
                    if (p.LifetimeCellsMined != cellsAtOrder)
                    {
                        failsInARow = 0;
                        if (p.Motor.X > 4.8 && p.Motor.Mode == MotorMode.Idle)
                        {
                            workX = p.Motor.X;
                            workY = p.Motor.Y;
                        }
                    }
                    if (workX > 11.0)
                    {
                        dir = -1;
                    }
                    else if (workX < 5.6)
                    {
                        dir = 1;
                    }
                    cellsAtOrder = p.LifetimeCellsMined;
                    int pendingBefore = p.PendingCount;
                    host.RightClickAt(workX + dir * 0.3, workY - 0.12);
                    lastClickAt = now;
                    clicks++;
                    if (p.PendingCount == pendingBefore)
                    {
                        // Nothing my miner may strike near that point: the click was refused on the spot.
                        refused++;
                        failsInARow++;
                        dir = -dir;
                        if (failsInARow % 4 == 0)
                        {
                            workX += 0.6 * dir;
                        }
                    }
                }
                yield return null;
            }
            host.SetSpeed(1f);
            double total = w.Clock.SimTime - t0;
            yield return GShot(outDir, "end");
            log.AppendLine();
            log.AppendLine("End at " + T(total) + " game time, " + (Time.realtimeSinceStartup - real0).ToString("0", CultureInfo.InvariantCulture) + " s wall-clock. Money " + Dollars(w.Wallet.BalanceCents) + ", earned in total " + Dollars(w.Wallet.LifetimeEarnedCents) + ", sales " + w.Sales.SalesCount + ", crew " + w.Crew.Count + ", my miner mined " + p.LifetimeCellsMined + " cells in " + p.SwingsExecuted + " swings, right clicks on the ground " + clicks + ", clicks refused or failed " + refused + ".");
            long workerCells = 0;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                workerCells += w.Crew.Workers[i].LifetimeCellsMined;
            }
            log.AppendLine("Workers mined " + workerCells + " cells. Developer money given in this run: none. Speed above x1: " + (speed > 1.01f));
            File.WriteAllText(Path.Combine(outDir, "first_run.txt"), log.ToString());
            File.WriteAllText(Path.Combine(outDir, "first_run_series.csv"), series.ToString());
            File.WriteAllText(Path.Combine(outDir, "econ.csv"), econ.Csv.ToString());
            host.SaveGame(true);
            yield return null;
            Application.Quit();
        }

        // ------------------------------------------------------------------ injected input (-dmInputRun <outDir>)

        private Vector2 injPos;
        private bool injLeft;
        private bool injRight;
        private int checksPassed;
        private int checksFailed;

        private Mouse injMouse;
        private Keyboard injKeyboard;

        private void QueueMouse()
        {
            Mouse m = injMouse;
            MouseState s = new MouseState();
            s.position = injPos;
            s = s.WithButton(MouseButton.Left, injLeft).WithButton(MouseButton.Right, injRight);
            InputSystem.QueueStateEvent(m, s);
            TourSyncPointer();
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                yield return null;
            }
        }

        private IEnumerator MoveTo(Vector2 p)
        {
            injPos = p;
            QueueMouse();
            yield return Frames(3);
        }

        private IEnumerator Button(bool right, bool down)
        {
            if (right)
            {
                injRight = down;
            }
            else
            {
                injLeft = down;
            }
            QueueMouse();
            yield return Frames(2);
        }

        private IEnumerator Click(Vector2 p, bool right)
        {
            yield return MoveTo(p);
            yield return Button(right, true);
            yield return Button(right, false);
        }

        private IEnumerator DragTo(Vector2 to, int steps)
        {
            Vector2 from = injPos;
            for (int i = 1; i <= steps; i++)
            {
                injPos = Vector2.Lerp(from, to, i / (float)steps);
                QueueMouse();
                yield return null;
            }
            yield return Frames(2);
        }

        /// <summary>Holds the given keys down together for this long (real seconds), then lets all of them go.</summary>
        private IEnumerator HoldKeys(float seconds, params Key[] keys)
        {
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(keys));
            yield return WaitReal(seconds);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
            yield return Frames(2);
        }

        /// <summary>
        /// Section 9 of the injected input run (design Logs/Overhaul_v5/design/wp4a_input_motor.md 7.2): A/D walk, Space jumps,
        /// F returns the view, W/S and the arrows move only the view. Queued Input System events, not the PC's keyboard.
        /// </summary>
        private IEnumerator MovementInputChecks(StringBuilder log)
        {
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            CameraController cam = host.CameraCtl;
            HudController hud = host.Hud;
            AgentMotor m = p.Motor;
            log.AppendLine("9. Walking and jumping (A/D, Space), the view keys (F, W/S, arrows)");
            p.CancelAll(w);
            w.PlaceAtHQ(p);
            log.AppendLine("  Setup by function call: my miner put back at the camp, orders cleared.");
            yield return TapKey(Key.F);
            yield return WaitReal(0.8f);
            // I8: the arrows pan and free the view.
            double fx = cam.FocusX;
            yield return HoldKeys(0.3f, Key.RightArrow);
            Check(log, "I8 the right arrow pans the view and frees it", !cam.Following && cam.FocusX > fx + 0.05, "following: " + cam.Following + ", view moved " + P(cam.FocusX - fx) + " m");
            // I1: F brings it back.
            yield return TapKey(Key.F);
            yield return Frames(3);
            Check(log, "I1 F returns the view to my miner", cam.Following, null);
            yield return WaitReal(0.8f);
            // I7: W/S while following move neither the miner nor the view mode.
            double px = m.X;
            yield return HoldKeys(0.4f, Key.W);
            yield return HoldKeys(0.4f, Key.S);
            Check(log, "I7 W and S while the view follows: my miner stays, the view keeps following", cam.Following && Math.Abs(m.X - px) < 1e-6, "following: " + cam.Following + ", miner moved " + P(m.X - px) + " m");
            // I3: a tap of A opens nothing.
            yield return TapKey(Key.A);
            yield return Frames(3);
            Check(log, "I3 a tap of A opens no window", hud.Panels.Open == PanelId.None, "open: " + hud.Panels.Open);
            yield return HoldKeys(0.3f, Key.D);
            // I4 (a): a free view that still shows the miner is left alone; D walks at walking speed.
            yield return HoldKeys(0.12f, Key.LeftArrow);
            bool freeView = !cam.Following;
            double fy = cam.FocusY;
            yield return HoldKeys(0.3f, Key.W);
            Check(log, "I7 W in the free view pans it up", freeView && cam.FocusY > fy + 0.02, "free: " + freeView + ", view moved " + P(cam.FocusY - fy) + " m");
            yield return HoldKeys(0.3f, Key.S);
            fx = cam.FocusX;
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D));
            yield return Frames(4);
            double t1 = w.Clock.SimTime;
            double x1 = m.X;
            yield return WaitReal(1.0f);
            double t2 = w.Clock.SimTime;
            double x2 = m.X;
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
            yield return Frames(3);
            double expected = p.EffectiveWalk * (t2 - t1);
            Check(log, "I4a D for 1 s with my miner in view: it walks at walking speed, the free view does not move", freeView && !cam.Following && Math.Abs(cam.FocusX - fx) < 1e-6 && Math.Abs((x2 - x1) - expected) <= 0.01, "walked " + P(x2 - x1) + " m in " + P(t2 - t1) + " game s, expected " + P(expected) + "; view moved " + P(cam.FocusX - fx) + " m");
            // I4 (b): steering a miner that is off the screen brings the view back on the frame of the key.
            cam.LookAt(m.X + 40.0, m.Y);
            yield return Frames(3);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.A));
            yield return Frames(3);
            bool cameBack = cam.Following;
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
            yield return WaitReal(0.8f);
            Check(log, "I4b A with my miner off the screen returns the view to it", cameBack, null);
            // I2: Space jumps and leaves the view alone.
            yield return HoldKeys(0.12f, Key.LeftArrow);
            bool wasFollowing = cam.Following;
            fx = cam.FocusX;
            int takeoffs = m.Takeoffs;
            int started = InputProbe.Count("jump Started");
            yield return TapKey(Key.Space);
            yield return WaitReal(1.0f);
            Check(log, "I2 Space is one jump and does not touch the view", m.Takeoffs == takeoffs + 1 && InputProbe.Count("jump Started") == started + 1 && cam.Following == wasFollowing && Math.Abs(cam.FocusX - fx) < 1e-6, "take-offs: " + (m.Takeoffs - takeoffs) + ", probe: " + (InputProbe.Count("jump Started") - started));
            yield return TapKey(Key.F);
            yield return WaitReal(0.8f);
            // I5: D + Space is a 2 m jump (empty backpack).
            int landings = m.Landings;
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D));
            yield return Frames(6);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D, Key.Space));
            yield return Frames(2);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D));
            yield return WaitReal(1.0f);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
            yield return Frames(3);
            double jumped = m.Jump.LandX - m.Jump.StartX;
            double wanted = 2.0 * p.LoadMul * p.LoadMul;
            Check(log, "I5 D + Space jumps " + P(wanted) + " m to the right", m.Landings == landings + 1 && Math.Abs(jumped - wanted) <= 0.1, "landings: " + (m.Landings - landings) + ", take-off to landing: " + P(jumped) + " m");
            // I9 (measured, not judged): Space pressed 1-3 frames before D takes off straight up.
            yield return WaitReal(4.0f);
            for (int lead = 1; lead <= 3; lead++)
            {
                takeoffs = m.Takeoffs;
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.Space));
                yield return Frames(lead);
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.Space, Key.A));
                yield return Frames(2);
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
                yield return WaitReal(4.0f);
                log.AppendLine("  I9 measured: Space " + lead + " frame(s) before A -> take-offs " + (m.Takeoffs - takeoffs) + ", direction of the jump " + m.Jump.P.Dir + " (0 = straight up)");
            }
            // I11 (measured, not judged): swapping from D to A with both down for 1-3 frames.
            for (int overlap = 1; overlap <= 3; overlap++)
            {
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D));
                yield return Frames(8);
                double before = m.X;
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D, Key.A));
                yield return Frames(overlap);
                double during = m.X;
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.A));
                yield return Frames(8);
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
                yield return Frames(3);
                log.AppendLine("  I11 measured: D then A with " + overlap + " frame(s) of both -> moved " + P(during - before) + " m while both were down (negative = already turned), " + P(m.X - during) + " m after");
            }
            yield return TapKey(Key.F);
            yield return WaitReal(0.6f);
            log.AppendLine();
        }

        private IEnumerator TapKey(Key k)
        {
            Keyboard kb = injKeyboard;
            InputSystem.QueueStateEvent(kb, new KeyboardState(k));
            yield return Frames(2);
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return Frames(2);
        }

        private Vector2 ScreenOf(double x, double y)
        {
            Vector3 s = host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(x, y, 0f));
            return new Vector2(s.x, s.y);
        }

        private static readonly Vector3[] cornerScratch = new Vector3[4];

        public static Vector2 CenterOf(RectTransform rt)
        {
            rt.GetWorldCorners(cornerScratch);
            return (cornerScratch[0] + cornerScratch[2]) * 0.5f;
        }

        private void Check(StringBuilder log, string name, bool ok, string detail)
        {
            if (ok)
            {
                checksPassed++;
            }
            else
            {
                checksFailed++;
            }
            log.AppendLine((ok ? "PASS  " : "FAIL  ") + name + (string.IsNullOrEmpty(detail) ? "" : "   [" + detail + "]"));
        }

        private static string P(double v)
        {
            return v.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private IEnumerator InputRun(string outDir)
        {
            Directory.CreateDirectory(outDir);
            // The window may not be in front while this runs: device events must still be taken.
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputProbe.Open(Path.Combine(outDir, "probe.log"));
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            HudController hud = host.Hud;
            CameraController cam = host.CameraCtl;
            StringBuilder log = new StringBuilder();
            // The PC's own mouse and keyboard are switched off for automated runs (AutomationInput); this run adds two
            // devices of its own, so nothing the person at the PC does can change the result.
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            log.AppendLine("Injected input run. Every mouse and key event below was a device state event queued for a mouse and a keyboard");
            log.AppendLine("added to the Input System for this run (InputSystem.QueueStateEvent). From there it took the game's normal path:");
            log.AppendLine("input actions, the UI input module, the HUD, the world pointer code. The PC's own devices were switched off.");
            log.AppendLine("Not covered here: the operating system and the physical device (see Tools/InputCheck for that).");
            log.AppendLine("Screen " + ViewSize.Width + "x" + ViewSize.Height + ", zoom " + cam.PixelsPerCell.ToString("0.##", CultureInfo.InvariantCulture) + " px/cell.");
            log.AppendLine();
            SetWeather(w, WeatherKind.Clear, 12);
            bool spawned = false;
            if (w.Crew.Count < 2)
            {
                DebugWorldTools.SpawnWorker(w, 6.4, 0.0);
                DebugWorldTools.SpawnWorker(w, 7.4, 0.0);
                spawned = true;
            }
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                w.Crew.StopWork(w.Crew.Workers[i]);
            }
            log.AppendLine("Setup by function call (not input): " + (spawned ? "two workers placed beside the camp and " : "") + "all workers told to stop, so they stand still to be clicked.");
            log.AppendLine();
            yield return WaitReal(2.0f);
            yield return GShot(outDir, "start_default_view");
            WorkerAgent a1 = w.Crew.Workers[1];
            double bodyMid = w.Defs.Balance.agentHeightMeters * 0.5;

            // --- 1. A click on the HUD reaches the HUD, and only the HUD.
            log.AppendLine("1. HUD and windows take the pointer");
            yield return MoveTo(CenterOf(hud.ProbeRect("upgrades")));
            Check(log, "pointer over the Upgrades button counts as over the UI", hud.PointerOverUi, null);
            yield return Button(false, true);
            yield return Button(false, false);
            Check(log, "left click on the Upgrades button opens the window", hud.Panels.Open == PanelId.Upgrades, "open: " + hud.Panels.Open);
            // The window is docked at the right now: the pointer goes to its header, not to the middle of the screen.
            Vector2 centre = CenterOf(hud.ProbeRect("panel_header"));
            yield return MoveTo(centre);
            bool overWindow = hud.PointerOverUi;
            int orders = InputProbe.Count("order");
            double fx = cam.FocusX;
            double fy = cam.FocusY;
            bool following = cam.Following;
            yield return Button(true, true);
            yield return Button(true, false);
            Check(log, "right click on the open window gives my miner no order", overWindow && InputProbe.Count("order") == orders && p.PendingCount == 0, "over window: " + overWindow + ", pending orders: " + p.PendingCount);
            yield return Button(false, true);
            yield return DragTo(centre + new Vector2(160f, 40f), 8);
            yield return Button(false, false);
            Check(log, "left drag that starts on the window does not move the view", cam.FocusX == fx && cam.FocusY == fy && cam.Following == following && InputProbe.Count("pan_begin") == 0, null);
            yield return TapKey(Key.Escape);
            Check(log, "Esc closes the window", hud.Panels.Open == PanelId.None, "open: " + hud.Panels.Open);
            log.AppendLine();

            // --- 2. The right button orders my miner.
            log.AppendLine("2. Right button = orders for my miner (one click, one swing)");
            long cells = p.LifetimeCellsMined;
            long swings = p.SwingsExecuted;
            yield return Click(ScreenOf(p.Motor.X + 1.3, -0.2), true);
            PlayerCommand firstOrder = p.Current ?? (p.Queue.Count > 0 ? p.Queue[0] : null);
            Check(log, "right click on ground gives one strike order", InputProbe.Count("order dig") == 1 && p.PendingCount == 1 && firstOrder != null && firstOrder.Type == PlayerCommandType.Mine, "pending: " + p.PendingCount + ", type: " + (firstOrder != null ? firstOrder.Type.ToString() : "none"));
            float until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && (p.SwingsExecuted == swings || p.PendingCount > 0 || p.IsSwinging))
            {
                yield return null;
            }
            Check(log, "the order is carried out (ground removed)", p.LifetimeCellsMined > cells, "cells mined: " + (p.LifetimeCellsMined - cells));
            yield return WaitReal(2.5f);
            Check(log, "one click was exactly one swing: my miner does not keep digging", p.SwingsExecuted == swings + 1 && p.PendingCount == 0, "swings: " + (p.SwingsExecuted - swings));
            swings = p.SwingsExecuted;
            Vector2 groundPt = ScreenOf(p.Motor.X + 0.3, -0.1);
            for (int i = 0; i < 3; i++)
            {
                yield return Click(groundPt, true);
            }
            Check(log, "three quick clicks wait their turn (three orders)", InputProbe.Count("order dig") == 4 && p.PendingCount == 3, "pending: " + p.PendingCount);
            until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && (p.PendingCount > 0 || p.IsSwinging))
            {
                yield return null;
            }
            yield return WaitReal(1.5f);
            Check(log, "and give exactly three swings", p.SwingsExecuted == swings + 3, "swings: " + (p.SwingsExecuted - swings));
            for (int i = 0; i < 3; i++)
            {
                yield return Click(groundPt, true);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(3);
            // Esc no longer clears the waiting orders (D9 N5, storyboard 9): it opens the system panel and leaves them.
            Check(log, "Esc with nothing else open opens the system panel and keeps my miner's waiting orders", host.Hud.Front.SystemOpen && InputProbe.Count("cancel_orders") == 0, "pending: " + p.PendingCount);
            yield return TapKey(Key.Escape);
            yield return Frames(3);
            Check(log, "a second Esc closes the system panel again", !host.Hud.Front.SystemOpen, null);
            // What follows starts from no orders, as it did when Esc cleared them: the chip's cross if it is still up.
            RectTransform queueCross = host.Hud.ProbeRect("queue_cancel");
            if (queueCross != null)
            {
                yield return Click(CenterOf(queueCross), false);
                yield return Frames(3);
            }
            p.CancelAll(w);
            yield return WaitReal(1.5f);
            yield return Click(ScreenOf(p.Motor.X - 0.8, 0.9), true);
            Check(log, "right click on open air gives a move order", InputProbe.Count("order move") == 1, null);
            yield return WaitReal(2.5f);
            log.AppendLine();

            // --- 3. The left button in the world: a drag moves the view, a click moves nothing.
            log.AppendLine("3. Left button: drag moves the view");
            yield return TapKey(Key.F);
            yield return WaitReal(1.2f);
            Check(log, "the normal view is the default", host.Mode == InteractionMode.Normal, "mode: " + host.Mode);
            Vector2 onA1 = ScreenOf(a1.Motor.X, a1.Motor.Y + bodyMid);
            yield return MoveTo(onA1);
            yield return Button(false, true);
            yield return DragTo(onA1 + new Vector2(3f, 2f), 2);
            yield return Button(false, false);
            Check(log, "a press that moves 4 px is still a click (the view does not move)", InputProbe.Count("pan_begin") == 0, null);
            fx = cam.FocusX;
            fy = cam.FocusY;
            orders = InputProbe.Count("order");
            Vector2 sky = ScreenOf(p.Motor.X + 0.5, 2.6);
            yield return MoveTo(sky);
            yield return Button(false, true);
            yield return DragTo(sky + new Vector2(-240f, 90f), 10);
            float metersPerPixel = 1f / (cam.PixelsPerCell * WorldConstants.PixelsPerUnit);
            bool midDrag = InputProbe.Count("pan_begin") == 1 && !cam.Following;
            yield return Button(false, false);
            double movedX = cam.FocusX - fx;
            double movedY = cam.FocusY - fy;
            Check(log, "a left drag of 240 x 90 px moves the view by that much and gives no order", midDrag && Math.Abs(movedX - 240f * metersPerPixel) < 0.03 && Math.Abs(movedY + 90f * metersPerPixel) < 0.03 && InputProbe.Count("order") == orders, "view moved " + P(movedX) + ", " + P(movedY) + " m; expected " + P(240f * metersPerPixel) + ", " + P(-90f * metersPerPixel));
            yield return GShot(outDir, "v_view_dragged");
            fx = cam.FocusX;
            fy = cam.FocusY;
            int pans = InputProbe.Count("pan_begin");
            yield return MoveTo(CenterOf(hud.ProbeRect("card")));
            yield return Button(false, true);
            yield return DragTo(centre, 8);
            yield return Button(false, false);
            Check(log, "a drag that starts on the miner card does not move the view", cam.FocusX == fx && cam.FocusY == fy && InputProbe.Count("pan_begin") == pans, null);
            int takeoffsBefore = p.Motor.Takeoffs;
            yield return TapKey(Key.Space);
            yield return WaitReal(1.0f);
            Check(log, "Space no longer moves the view (it is the jump key now)", !cam.Following && p.Motor.Takeoffs == takeoffsBefore + 1, "following: " + cam.Following + ", take-offs: " + (p.Motor.Takeoffs - takeoffsBefore));
            yield return TapKey(Key.F);
            yield return WaitReal(1.0f);
            Check(log, "F returns the view to my miner", cam.Following, null);
            log.AppendLine();

            // --- 5. Typing.
            log.AppendLine("5. Shortcuts while a text field has the keyboard");
            // The crew sheet has its search field from the twelfth worker on (critique round 3, D4): the crew is made up to
            // twelve, the newcomers placed far left of the camp and stopped, so nothing else in this run meets them.
            int added = 0;
            while (w.Crew.Count < 12)
            {
                WorkerAgent extra = DebugWorldTools.SpawnWorker(w, -14.0 - added * 0.8, 0.0);
                w.Crew.StopWork(extra);
                added++;
            }
            if (added > 0)
            {
                log.AppendLine("  Setup by function call (not input): " + added + " more workers placed far left of the camp and stopped (the search field comes with the twelfth).");
            }
            yield return TapKey(Key.E);
            Check(log, "C opens the crew window", hud.Panels.Open == PanelId.Crew, "open: " + hud.Panels.Open);
            yield return Frames(3);
            InputField field = hud.GetComponentInChildren<InputField>(false);
            if (field == null)
            {
                Check(log, "the crew window has a search field", false, null);
            }
            else
            {
                yield return Click(CenterOf((RectTransform)field.transform), false);
                yield return Frames(2);
                Check(log, "clicking the search field gives it the keyboard", hud.KeyboardCaptured, null);
                int recalls = InputProbe.Count("recall");
                int tools = InputProbe.Count("tool");
                bool wasFollowing = cam.Following;
                double fieldX = p.Motor.X;
                int fieldTakeoffs = p.Motor.Takeoffs;
                int fieldTries = p.Motor.LastJumpTrySerial;
                Key[] keys = { Key.V, Key.G, Key.U, Key.B, Key.Tab, Key.P, Key.Space, Key.T, Key.A, Key.D, Key.O, Key.F };
                for (int i = 0; i < keys.Length; i++)
                {
                    yield return TapKey(keys[i]);
                }
                Key[] held = { Key.A, Key.D, Key.Space };
                for (int i = 0; i < held.Length; i++)
                {
                    yield return HoldKeys(0.5f, held[i]);
                }
                Check(log, "V, G, U, B, Tab, P, Space, T, A, D, O and F do nothing to the game while the field has the keyboard (my miner does not move or jump)", host.Mode == InteractionMode.Normal && hud.Panels.Open == PanelId.Crew && InputProbe.Count("recall") == recalls && InputProbe.Count("tool") == tools && !host.IsPaused && cam.Following == wasFollowing && Math.Abs(p.Motor.X - fieldX) < 1e-6 && p.Motor.Takeoffs == fieldTakeoffs && p.Motor.LastJumpTrySerial == fieldTries, "mode: " + host.Mode + ", open: " + hud.Panels.Open + ", paused: " + host.IsPaused + ", miner moved " + P(p.Motor.X - fieldX) + " m, take-offs: " + (p.Motor.Takeoffs - fieldTakeoffs));
                // D goes down in the field and stays down while Esc gives the keyboard back: it must not start walking.
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D));
                yield return Frames(3);
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D, Key.Escape));
                yield return Frames(2);
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.D));
                yield return WaitReal(0.5f);
                bool latched = !hud.KeyboardCaptured && Math.Abs(p.Motor.X - fieldX) < 1e-6;
                InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
                yield return Frames(3);
                yield return HoldKeys(0.4f, Key.D);
                Check(log, "D held since before the field let go does not walk; pressed again it does", latched && p.Motor.X > fieldX + 0.05, "still after Esc: " + latched + ", moved after the new press: " + P(p.Motor.X - fieldX) + " m");
                yield return HoldKeys(0.4f, Key.A);
                // The field is already free here: the Esc below is taken by the crew window.
                Check(log, "Esc gave the keyboard back and left the window open", !hud.KeyboardCaptured && hud.Panels.Open == PanelId.Crew, null);
            }
            yield return TapKey(Key.Escape);
            Check(log, "Esc then closes the window", hud.Panels.Open == PanelId.None, null);
            log.AppendLine("  (Characters appearing in the field come from the operating system's text input, which this run does not produce.)");
            log.AppendLine();

            // --- 6. Instant return.
            log.AppendLine("6. Instant return (G): no waiting time, no repeat, no sale");
            yield return TapKey(Key.F);
            yield return WaitReal(1.0f);
            double px = p.Motor.X;
            yield return TapKey(Key.G);
            Check(log, "before it is bought, G does nothing", InputProbe.Count("recall Locked") == 1 && Math.Abs(p.Motor.X - px) < 0.5, null);
            RectTransform recallRect = hud.ProbeRect("recall");
            Check(log, "the Return button is on the miner card before it is bought (locked, with its price)", recallRect != null && recallRect.gameObject.activeInHierarchy && !p.RecallUnlocked, null);
            yield return GShot(outDir, "recall_locked_card");
            if (recallRect != null && recallRect.gameObject.activeInHierarchy)
            {
                yield return MoveTo(CenterOf(recallRect));
                yield return WaitReal(0.9f);
                yield return GShot(outDir, "recall_locked_tooltip");
            }
            long price = w.Upgrades.NextCost(w.Defs.GetUpgrade("player.recall"));
            w.Wallet.Earn(price);
            bool bought = DebugWorldTools.BuyWithChain(w, "player.recall");
            w.ApplyAllStats();
            log.AppendLine("  Setup by function call: the price (" + Dollars(price) + ") was given as developer money and the unlock bought: " + bought);
            yield return WaitReal(0.6f);
            Check(log, "after buying, the Return button is unlocked", hud.ProbeRect("recall") != null && hud.ProbeRect("recall").gameObject.activeInHierarchy && p.RecallUnlocked, null);
            yield return GShot(outDir, "recall_unlocked_card");
            Facility hq = w.Facilities.HQ;
            yield return Click(ScreenOf(p.Motor.X + 5.5, 0.9), true);
            yield return WaitReal(2.0f);
            double awayX = p.Motor.X;
            yield return Click(ScreenOf(p.Motor.X + 5.0, 0.9), true);
            yield return Frames(1);
            string phase = p.Current != null ? p.Current.Phase.ToString() : (p.Queue.Count > 0 ? "queued" : "none");
            PathQuery lateQuery = p.Current != null ? p.Current.Query : null;
            long salesBefore = w.Sales.SalesCount;
            yield return TapKey(Key.G);
            Check(log, "G returns my miner to the camp at once (order was: " + phase + ")", InputProbe.Count("recall Done") == 1 && Math.Abs(p.Motor.X - hq.x) < 1.5 && Math.Abs(p.Motor.Y) < 0.05 && p.Current == null && p.Queue.Count == 0, "was at x " + P(awayX) + ", now at x " + P(p.Motor.X) + ", y " + P(p.Motor.Y));
            double homeX = p.Motor.X;
            double homeY = p.Motor.Y;
            for (int i = 0; i < 8; i++)
            {
                yield return TapKey(Key.G);
            }
            Check(log, "pressing G eight more times does nothing more (already at the camp)", InputProbe.Count("recall Done") == 1 && InputProbe.Count("recall AtCamp") == 8 && p.Motor.X == homeX && p.Motor.Y == homeY && w.RecallsUsed == 1, "returns done: " + InputProbe.Count("recall Done") + ", ignored: " + InputProbe.Count("recall AtCamp"));
            yield return WaitReal(2.5f);
            Check(log, "the route asked for just before the return never moves my miner afterwards", p.Motor.X == homeX && p.Motor.Y == homeY && p.Current == null && p.Motor.Mode == MotorMode.Idle, "route request " + (lateQuery == null ? "was not started yet" : "status: " + lateQuery.Status) + ", miner at x " + P(p.Motor.X));
            Check(log, "returning sold nothing", w.Sales.SalesCount == salesBefore, "sales: " + (w.Sales.SalesCount - salesBefore));
            yield return Click(ScreenOf(p.Motor.X + 3.0, 0.9), true);
            yield return WaitReal(2.0f);
            Check(log, "a new order given after the return is carried out from the camp", p.Motor.X > homeX + 0.8, "miner at x " + P(p.Motor.X));
            yield return TapKey(Key.G);
            Check(log, "no waiting time: G a few seconds later returns my miner again", InputProbe.Count("recall Done") == 2 && Math.Abs(p.Motor.X - hq.x) < 1.5, "returns done: " + InputProbe.Count("recall Done"));
            yield return Click(ScreenOf(p.Motor.X + 3.0, 0.9), true);
            yield return WaitReal(1.5f);
            yield return Click(CenterOf(hud.ProbeRect("recall")), false);
            Check(log, "a click on the Return button does the same", InputProbe.Count("recall Done") == 3 && Math.Abs(p.Motor.X - hq.x) < 1.5, "returns done: " + InputProbe.Count("recall Done"));
            yield return GShot(outDir, "recall_used");
            log.AppendLine();

            // --- 7. A press that shrinks its button keeps the place that takes the click (critique round 2, P4).
            log.AppendLine("7. A press near the edge of a wide button");
            yield return Click(CenterOf(hud.ProbeRect("more")), false);
            yield return Frames(6);
            RectTransform row0 = hud.ProbeRect("more_item0");
            if (row0 == null)
            {
                Check(log, "the more menu shows its first row", false, null);
            }
            else
            {
                // 2 px inside the left end, held for 12 frames (the press shrinks the row to 95 % in 60 ms, which moves
                // its left edge 6 px inwards), released there.
                row0.GetWorldCorners(cornerScratch);
                Vector2 edge = new Vector2(cornerScratch[0].x + 2f, (cornerScratch[0].y + cornerScratch[1].y) * 0.5f);
                float rowWidth = cornerScratch[2].x - cornerScratch[0].x;
                UiButtonFx rowFx = row0.GetComponent<UiButtonFx>();
                yield return MoveTo(edge);
                yield return Button(false, true);
                // Frame by frame while it is held: the row must keep the pointer (no exit and enter as the face shrinks).
                int lost = 0;
                for (int i = 0; i < 12; i++)
                {
                    yield return null;
                    if (rowFx != null && !rowFx.Hover)
                    {
                        lost++;
                    }
                }
                yield return Button(false, false);
                yield return Frames(2);
                Check(log, "a press held 2 px inside the left end of a " + Mathf.RoundToInt(rowWidth) + " px menu row keeps the pointer on the row and is a click when released there (opens the log)", hud.Panels.Open == PanelId.Log && rowFx != null && lost == 0, "open: " + hud.Panels.Open + ", held frames the row lost the pointer: " + lost + " of 12");
            }
            yield return TapKey(Key.Escape);
            yield return Frames(3);
            log.AppendLine();
            yield return MovementInputChecks(log);
            log.AppendLine("Result: " + checksPassed + " passed, " + checksFailed + " failed.");
            File.WriteAllText(Path.Combine(outDir, "input_run.txt"), log.ToString());
            InputProbe.Close();
            yield return null;
            Application.Quit();
        }

        // ------------------------------------------------------------------ route jumps (-dmJumpShots <outDir>)

        /// <summary>
        /// A worker and my miner (injected right click, so the order comes through the mouse device) take the same route jump
        /// over a pit, frame by frame (patches/WP5QA_to_WP4a.md). The ground is a dug room under open ground beside the camp
        /// with a shaft to the surface: dug space is explored and lit, so take-off, apex and landing are on visible ground.
        /// Use with -dmFixedStep -dmFixedStepHz 60 -dmOffscreen WxH. Writes f0000.png..., telemetry.csv and capture.txt;
        /// exit code 4 when a body did not jump exactly once.
        /// </summary>
        private IEnumerator JumpShots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            InputProbe.Open(Path.Combine(outDir, "probe.log"));
            GameBootstrap.FixedStep = true;
            UiTime.FixedStep = 1f / GameBootstrap.FixedStepHz;
            host.InitAll(null);
            host.EndTutorial();
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            CameraController cam = host.CameraCtl;
            NavGrid nav = w.Nav;
            SetWeather(w, WeatherKind.Clear, 12);
            cam.EdgeScrollEnabled = false;
            yield return Frames(60);
            // Room 14 m x 2.6 m, floor 3.4 m down; a 1.2 m pit, 1 m deep (a gap: no floor within 0.3 m); a shaft up for daylight.
            double x0 = Math.Round(cam.CampFrameMaxX + 6.0);
            double floor = -3.4;
            DebugWorldTools.Carve(w, x0, floor, x0 + 14.0, -0.8);
            DebugWorldTools.Carve(w, x0, -0.8, x0 + 1.2, 0.0);
            double pit = x0 + 7.0;
            DebugWorldTools.Carve(w, pit, floor - 1.0, pit + 1.2, floor);
            nav.Refresh();
            StringBuilder note = new StringBuilder();
            int row = NavGrid.NavOfMeters(floor);
            int bx = 0;
            int btx = 0;
            int bty = 0;
            byte mask = 0;
            int nx0;
            int ny0;
            nav.NodeOfFoot(pit - 3.0, floor, out nx0, out ny0);
            for (int nx = nx0; nx < nx0 + 40 && mask != 7; nx++)
            {
                int tx;
                int ty;
                byte m = NavJumps.EdgeMask(nav, w.Engine, nx, row, 1, out tx, out ty);
                if (m == 7)
                {
                    mask = m;
                    bx = nx;
                    btx = tx;
                    bty = ty;
                }
            }
            note.AppendLine("seed " + w.Seed + ", room x " + P(x0) + ".." + P(x0 + 14.0) + " m, floor " + P(floor) + " m, pit x " + P(pit) + ".." + P(pit + 1.2) + " m (1 m deep), ground carved by DebugWorldTools (not input)");
            if (mask != 7)
            {
                note.AppendLine("no jump edge for every load band at the pit: NOT RUN");
                File.WriteAllText(Path.Combine(outDir, "capture.txt"), note.ToString());
                yield return null;
                Application.Quit(4);
                yield break;
            }
            WorldPoint from = nav.FootOf(bx, row);
            WorldPoint land = nav.FootOf(btx, bty);
            note.AppendLine("edge: node (" + bx + "," + row + ") foot " + P(from.x) + "," + P(from.y) + " -> node (" + btx + "," + bty + ") foot " + P(land.x) + "," + P(land.y) + ", load bands " + mask);
            p.CancelAll(w);
            p.Motor.Teleport(nav, bx - 12, row);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, from.x - 0.6, floor);
            w.Crew.StopWork(a, true);
            a.Motor.Teleport(nav, bx - 6, row);
            cam.ZoomIndex = 3;
            cam.LookAt((from.x + land.x) * 0.5, floor + 1.2);
            yield return Frames(90);
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = btx + 5;
            q.GoalNy = bty;
            w.Paths.RunImmediate(q);
            bool routed = q.Status == QueryStatus.Succeeded;
            if (routed)
            {
                a.Motor.SetPath(w, a, q.Steps);
            }
            // My miner's order is a right click of the injected mouse on the open space above the goal node.
            WorldPoint goal = nav.FootOf(btx + 7, bty);
            int ordersBefore = InputProbe.Count("order");
            yield return Click(ScreenOf(goal.x, goal.y + 0.5), true);
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("frame,sim,file,minerX,minerY,minerMode,minerPlanned,workerX,workerY,workerMode,workerWaiting,camFollowing,camX,camY");
            int saved = 0;
            int quiet = 0;
            for (int frame = 0; frame < 1500 && quiet < 45; frame++)
            {
                yield return null;
                bool busy = p.Motor.Mode != MotorMode.Idle || a.Motor.Mode != MotorMode.Idle;
                quiet = busy ? 0 : quiet + 1;
                bool air = p.Motor.Airborne || a.Motor.Airborne;
                string file = "";
                if ((air || frame % 3 == 0) && saved < 400)
                {
                    Texture2D tex = ViewSize.Grab();
                    if (tex != null)
                    {
                        file = "f" + saved.ToString("0000", CultureInfo.InvariantCulture) + ".png";
                        File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
                        Destroy(tex);
                        saved++;
                    }
                }
                csv.Append(frame).Append(',').Append(w.Clock.SimTime.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(file).Append(',')
                    .Append(p.Motor.X.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(p.Motor.Y.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(p.Motor.Mode).Append(',').Append(p.Motor.PlannedJumpActive ? 1 : 0).Append(',')
                    .Append(a.Motor.X.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(a.Motor.Y.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(a.Motor.Mode).Append(',').Append(a.Motor.JumpWaiting ? 1 : 0).Append(',')
                    .Append(cam.Following ? 1 : 0).Append(',').Append(cam.FocusX.ToString("F3", CultureInfo.InvariantCulture)).Append(',').Append(cam.FocusY.ToString("F3", CultureInfo.InvariantCulture)).AppendLine();
            }
            bool ok = routed && a.Motor.Takeoffs == 1 && a.Motor.Landings == 1 && p.Motor.Takeoffs == 1 && p.Motor.Landings == 1 && a.Motor.PlannedJumpFails + p.Motor.PlannedJumpFails == 0 && saved > 20;
            note.AppendLine("view " + ViewSize.Width + "x" + ViewSize.Height + ", zoom index " + cam.ZoomIndex + ", fixed step " + GameBootstrap.FixedStep + " at " + GameBootstrap.FixedStepHz + " Hz, frames saved " + saved);
            note.AppendLine("my miner (injected right click, order events seen by the probe: " + (InputProbe.Count("order") - ordersBefore) + "): take-offs " + p.Motor.Takeoffs + ", landings " + p.Motor.Landings + ", planned-jump failures " + p.Motor.PlannedJumpFails + ", jump " + P(p.Motor.Jump.StartX) + " -> " + P(p.Motor.Jump.LandX) + " m, ends at " + P(p.Motor.X) + "," + P(p.Motor.Y));
            note.AppendLine("worker (route by function call" + (routed ? "" : ", NO ROUTE: " + q.FailReason) + "): take-offs " + a.Motor.Takeoffs + ", landings " + a.Motor.Landings + ", planned-jump failures " + a.Motor.PlannedJumpFails + ", jump " + P(a.Motor.Jump.StartX) + " -> " + P(a.Motor.Jump.LandX) + " m, ends at " + P(a.Motor.X) + "," + P(a.Motor.Y));
            note.AppendLine("Result: " + (ok ? "PASS" : "FAIL") + " (each body jumps exactly once and lands, no planned jump fails)");
            File.WriteAllText(Path.Combine(outDir, "capture.txt"), note.ToString());
            File.WriteAllText(Path.Combine(outDir, "telemetry.csv"), csv.ToString());
            InputProbe.Close();
            yield return null;
            Application.Quit(ok ? 0 : 4);
        }

        // ------------------------------------------------------------------ video frames (-dmRecord <outDir>)

        /// <summary>
        /// JPG frames of the mine as it runs, at -dmRecordFps (12) for -dmRecordSeconds (40) of wall-clock time, each frame
        /// halved to keep the files small. Nothing is ordered or changed: the save in -dmSaveDir simply plays on.
        /// Tools/InputCheck/frames_to_avi.js turns the frames into a video.
        /// </summary>
        private IEnumerator Record(string outDir)
        {
            Directory.CreateDirectory(outDir);
            GameWorld w = host.World;
            float seconds = ArgFloat("-dmRecordSeconds", 40f);
            float fps = ArgFloat("-dmRecordFps", 12f);
            CameraController cam = host.CameraCtl;
            float zoom = ArgFloat("-dmRecordZoom", -1f);
            if (zoom >= 0f)
            {
                cam.ZoomIndex = Mathf.Clamp(Mathf.RoundToInt(zoom), 0, cam.ZoomPixelsPerCell.Length - 1);
            }
            if (GameBootstrap.Arg("-dmRecordX") != null)
            {
                cam.LookAt(ArgFloat("-dmRecordX", 0f), ArgFloat("-dmRecordY", 0f));
            }
            yield return WaitReal(2.0f);
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            Texture2D small = null;
            Color32[] outPixels = null;
            int frame = 0;
            float start = Time.realtimeSinceStartup;
            long sales0 = w.Sales.SalesCount;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                float due = start + frame / fps;
                while (Time.realtimeSinceStartup < due)
                {
                    yield return null;
                }
                yield return endOfFrame;
                Texture2D full = ViewSize.Grab();
                Color32[] src = full.GetPixels32();
                int sw = full.width;
                int sh = full.height;
                int dw = sw / 2;
                int dh = sh / 2;
                if (small == null)
                {
                    small = new Texture2D(dw, dh, TextureFormat.RGB24, false);
                    outPixels = new Color32[dw * dh];
                }
                for (int y = 0; y < dh; y++)
                {
                    int r0 = y * 2 * sw;
                    int r1 = r0 + sw;
                    int o = y * dw;
                    for (int x = 0; x < dw; x++)
                    {
                        Color32 a = src[r0 + x * 2];
                        Color32 b = src[r0 + x * 2 + 1];
                        Color32 c = src[r1 + x * 2];
                        Color32 d = src[r1 + x * 2 + 1];
                        outPixels[o + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) >> 2), (byte)((a.g + b.g + c.g + d.g + 2) >> 2), (byte)((a.b + b.b + c.b + d.b + 2) >> 2), 255);
                    }
                }
                Destroy(full);
                small.SetPixels32(outPixels);
                File.WriteAllBytes(Path.Combine(outDir, "f" + frame.ToString("0000", CultureInfo.InvariantCulture) + ".jpg"), small.EncodeToJPG(82));
                frame++;
            }
            File.WriteAllText(Path.Combine(outDir, "record.txt"), "frames " + frame + " fps " + fps.ToString("0.##", CultureInfo.InvariantCulture) + " seconds " + seconds.ToString("0.#", CultureInfo.InvariantCulture) + " size " + (small != null ? small.width + "x" + small.height : "?") + "\ncrew " + w.Crew.Count + ", sales during the recording " + (w.Sales.SalesCount - sales0) + ", developer tools used in this save: " + w.DevToolsUsed + "\n");
            yield return null;
            Application.Quit();
        }
    }

    /// <summary>
    /// -dmInputProbe &lt;dir&gt;: an ordinary interactive game that also writes, four times a second, where things are on
    /// the screen and what state the controls are in (state.txt), next to the InputProbe event log (probe.log). A script
    /// outside the game reads these to aim real operating-system mouse and key events and to see what they did.
    /// </summary>
    public sealed class InputProbeWriter : MonoBehaviour
    {
        public GameBootstrap Host;
        public string Dir;
        private float next;

        private void Update()
        {
            if (Host == null || Host.World == null || Time.realtimeSinceStartup < next)
            { return; }
            next = Time.realtimeSinceStartup + 0.25f;
            GameWorld w = Host.World;
            HudController hud = Host.Hud;
            CameraController cam = Host.CameraCtl;
            PlayerAgent p = w.Player;
            StringBuilder s = new StringBuilder();
            CultureInfo inv = CultureInfo.InvariantCulture;
            s.AppendLine("frame=" + Time.frameCount);
            s.AppendLine("screen=" + ViewSize.Width + "," + ViewSize.Height);
            s.AppendLine("focused=" + Application.isFocused);
            s.AppendLine("menu=" + Host.MenuOpen);
            s.AppendLine("mode=" + Host.Mode);
            s.AppendLine("panel=" + hud.Panels.Open);
            s.AppendLine("following=" + cam.Following);
            s.AppendLine("focus=" + cam.FocusX.ToString("0.000", inv) + "," + cam.FocusY.ToString("0.000", inv));
            s.AppendLine("player=" + p.Motor.X.ToString("0.000", inv) + "," + p.Motor.Y.ToString("0.000", inv));
            s.AppendLine("pending=" + p.PendingCount);
            s.AppendLine("cells=" + p.LifetimeCellsMined);
            s.AppendLine("recall_unlocked=" + p.RecallUnlocked);
            s.AppendLine("recalls=" + w.RecallsUsed);
            s.AppendLine("swings=" + p.SwingsExecuted);
            s.AppendLine("kb_captured=" + hud.KeyboardCaptured);
            s.AppendLine("over_ui=" + hud.PointerOverUi);
            s.AppendLine("pointer=" + Host.PointerScreen.x.ToString("0", inv) + "," + Host.PointerScreen.y.ToString("0", inv));
            InputField field = hud.GetComponentInChildren<InputField>(false);
            s.AppendLine("field_text=" + (field != null ? field.text : ""));
            int zones = 0;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                if (w.Crew.Workers[i].HasZone)
                {
                    zones++;
                }
            }
            s.AppendLine("crew=" + w.Crew.Count);
            s.AppendLine("zones=" + zones);
            Pt(s, "pt.rock", p.Motor.X + 1.3, -0.25);
            Pt(s, "pt.air", p.Motor.X + 2.5, 0.9);
            Pt(s, "pt.sky", p.Motor.X + 0.5, 2.6);
            double mid = w.Defs.Balance.agentHeightMeters * 0.5;
            for (int i = 0; i < w.Crew.Workers.Count && i < 2; i++)
            {
                Pt(s, "pt.worker" + i, w.Crew.Workers[i].Motor.X, w.Crew.Workers[i].Motor.Y + mid);
            }
            // panel_header: the open window is docked at the right, so the OS check aims its "click on the window" there.
            string[] ids = { "upgrades", "crew", "card", "recall", "panel_header" };
            for (int i = 0; i < ids.Length; i++)
            {
                RectTransform rt = hud.ProbeRect(ids[i]);
                if (rt != null && rt.gameObject.activeInHierarchy)
                {
                    Vector2 c = AutomationRunner.CenterOf(rt);
                    s.AppendLine("ui." + ids[i] + "=" + c.x.ToString("0", inv) + "," + c.y.ToString("0", inv));
                }
            }
            if (field != null)
            {
                Vector2 c = AutomationRunner.CenterOf((RectTransform)field.transform);
                s.AppendLine("ui.search=" + c.x.ToString("0", inv) + "," + c.y.ToString("0", inv));
            }
            try
            {
                string tmp = Path.Combine(Dir, "state.tmp");
                File.WriteAllText(tmp, s.ToString());
                string dst = Path.Combine(Dir, "state.txt");
                if (File.Exists(dst))
                {
                    File.Delete(dst);
                }
                File.Move(tmp, dst);
            }
            catch (IOException)
            {
                // The reader had the file open: the next write is a quarter of a second away.
            }
        }

        private void Pt(StringBuilder s, string name, double x, double y)
        {
            Vector3 v = Host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(x, y, 0f));
            s.AppendLine(name + "=" + v.x.ToString("0", CultureInfo.InvariantCulture) + "," + v.y.ToString("0", CultureInfo.InvariantCulture));
        }
    }
}
