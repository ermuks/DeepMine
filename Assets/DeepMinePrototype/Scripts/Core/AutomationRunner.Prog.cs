using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace DeepMine
{
    /// <summary>
    /// Progression measurement for the balance runs (Logs/Overhaul_v5/balance/targets.md §8.4): prog_events.csv (one row per
    /// hire, level-up, sale, unlock, resume, first work, rescue ...), prog_minute.csv (one row per game minute: levels, stage,
    /// grams sold by tier, resume queue, idle seconds by kind, hard-rock counters) and prog_summary.json. Runs only inside
    /// -dmFirstRun / -dmAutoRun: it subscribes to the game's events, the game itself is not changed. Also here: the
    /// -dmBalanceCfg tuning argument, the -dmLate1 probe and the runner's "resume seen" policy.
    /// Times are milliseconds of game time since the log started (= the run's minute 0).
    /// </summary>
    public sealed partial class AutomationRunner
    {
        public sealed class ProgressLog
        {
            public static ProgressLog Active;
            public const string EventHeader = "game_ms,event,worker,lv_from,lv_to,tier,q_tier,grams,xp_milli,sale_point,stage,r_level,r_stage,queue,unseen,aux,text";
            public const string MinuteHeader = "minute,crew,max_level,lv_1_9,lv_10_19,lv_20_29,lv_30_39,lv_40_49,lv_50_up,stage,sold_g_t1,sold_g_t2,sold_g_t3,sold_g_t4,sold_g_t5,sold_g_t6,player_sold_g,level_ups,worker_sales,player_sales,bad_tier_sales,no_point_sales,worker_strikes,level_blocked_strikes,level_blocked_cells,struck_cells,worker_cells,queue,queue_unseen,queue_s1,queue_s2,queue_s3,queue_s4,queue_s5,queue_s6,queue_blocked_ms,idle_ms,no_work_ms,no_eligible_ms,stuck_ms,searching_ms,stopped_ms,worker_ms,rescues,rescues_jump,front_depth_cm,shaft_block_toggles,hr_planned_swings,hr_clipped_ms,hr_last_opened_ms,hr_last_closed_ms,hr_toggles,power_for_sale,up_power,up_move,up_range,up_backpack,up_mine_rate,up_stamina,earned_cents,money_cents";
            /// <summary>Top-level BalanceData fields -dmBalanceCfg may set (design wp6u M7): read every use or re-applied below.</summary>
            private static readonly string[] CfgAllowed =
            {
                "workerHardStepPermille", "workerHardCapPermille", "workerHardRepayPermille", "workerHardDebtCapPermille", "workerHardSellMinPermille", "workerHardSampleMinCells", "unloadSeconds"
            };
            private readonly GameWorld w;
            private readonly string dir;
            private double t0;
            private bool started;
            private readonly StringBuilder ev = new StringBuilder(1 << 16);
            private readonly StringBuilder min = new StringBuilder(1 << 14);
            private readonly StringBuilder cfgNote = new StringBuilder();
            private readonly string strategy;
            private readonly bool markSeen;
            private double nextSample;
            private double lastSample;
            private double nextMinute;
            private int minuteIndex;
            private bool[] known = new bool[256];
            private bool[] worked = new bool[256];
            private bool[] late = new bool[256];
            private readonly long[] soldGrams = new long[8];
            private readonly bool[] minedTier = new bool[8];
            private int minedTiersLeft;
            private long playerSoldGrams;
            private long levelUps;
            private long workerSales;
            private long playerSales;
            private long badTierSales;
            private long noPointSales;
            private long workerStrikes;
            private long struckCells;
            private long idleMs;
            private long noWorkMs;
            private long noEligibleMs;
            private long stuckMs;
            private long searchingMs;
            private long stoppedMs;
            private long workerMs;
            private int rescues;
            private int rescuesJump;
            private int shaftToggles;
            private int hardToggles;
            private double hardOpened = -1.0;
            private double hardClosed = -1.0;
            private readonly double[] depthMarks = { 350.0, 700.0, 1000.0 };
            private int depthNext;
            private double[] lateAt = new double[0];
            private int lateNext;
            private int lateHired;
            private bool closed;
            private readonly int[] hist = new int[6];
            private readonly int[] queueByStage = new int[8];

            /// <summary>Starts the log for a balance run (once; null outside -dmFirstRun / -dmAutoRun).</summary>
            public static ProgressLog Ensure(GameWorld world)
            {
                if (Active != null)
                { return Active; }
                string outDir = GameBootstrap.Arg("-dmAutoRun") ?? GameBootstrap.Arg("-dmFirstRun");
                if (string.IsNullOrEmpty(outDir) || world == null)
                { return null; }
                Active = new ProgressLog(world, outDir);
                return Active;
            }

            private ProgressLog(GameWorld world, string outDir)
            {
                w = world;
                dir = outDir;
                Directory.CreateDirectory(dir);
                t0 = w.Clock.SimTime;
                nextSample = t0;
                lastSample = t0;
                nextMinute = t0;
                strategy = (GameBootstrap.Arg("-dmStrategy") ?? "").ToLowerInvariant();
                // Seen policy (targets §4.1, §4.4): the scripted player opens the list on every new resume, and what the
                // investor has had in front of it counts as looked at. -dmProgNoSeen leaves the queue untouched.
                markSeen = !GameBootstrap.HasArg("-dmProgNoSeen");
                minedTiersLeft = Math.Min(6, w.Defs.Progression.MaxTier);
                ApplyBalanceCfg();
                string lateArg = GameBootstrap.Arg("-dmLate1");
                if (!string.IsNullOrEmpty(lateArg))
                {
                    string[] parts = lateArg.Split(',');
                    lateAt = new double[parts.Length];
                    for (int i = 0; i < parts.Length; i++)
                    {
                        double m;
                        lateAt[i] = double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out m) ? t0 + m * 60.0 : double.MaxValue;
                    }
                    Array.Sort(lateAt);
                }
                File.WriteAllText(Path.Combine(dir, "prog_events.csv"), EventHeader + "\n");
                File.WriteAllText(Path.Combine(dir, "prog_minute.csv"), MinuteHeader + "\n");
                w.Sold += OnSold;
                w.Struck += OnStruck;
                w.Progression.LevelUp += OnLevelUp;
                w.Progression.FirstTierSale += OnFirstTierSale;
                w.Recruitment.ResumeArrived += OnResumeArrived;
                w.Recruitment.ResumeSeen += OnResumeSeen;
                w.Recruitment.ResumeEvicted += OnResumeEvicted;
                w.Recruitment.StageUnlocked += OnStageUnlocked;
                w.Recruitment.BlockedChanged += OnBlockedChanged;
                w.Crew.WorkerRescued += OnRescued;
                w.Crew.WorkerDismissed += OnDismissed;
                UnityEngine.Application.quitting += Close;
                ScanHires(t0);
                WriteSummary(false);
            }

            /// <summary>-dmBalanceCfg name=value,... or a file of name=value lines: sets allowed Balance fields for this run only.</summary>
            private void ApplyBalanceCfg()
            {
                string arg = GameBootstrap.Arg("-dmBalanceCfg");
                if (string.IsNullOrEmpty(arg))
                { return; }
                string text = arg;
                if (File.Exists(arg))
                {
                    text = File.ReadAllText(arg).Replace("\r", "").Replace('\n', ',');
                }
                CultureInfo inv = CultureInfo.InvariantCulture;
                BalanceData b = w.Defs.Balance;
                string[] parts = text.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    if (p.Length == 0 || p[0] == '#')
                    { continue; }
                    string[] kv = p.Split('=');
                    string name = kv[0].Trim();
                    System.Reflection.FieldInfo f = Array.IndexOf(CfgAllowed, name) >= 0 ? typeof(BalanceData).GetField(name) : null;
                    double v;
                    if (kv.Length != 2 || f == null || !double.TryParse(kv[1].Trim(), NumberStyles.Float, inv, out v))
                    {
                        cfgNote.Append(name).Append("=REJECTED;");
                        continue;
                    }
                    if (f.FieldType == typeof(int))
                    {
                        f.SetValue(b, (int)Math.Round(v));
                    }
                    else if (f.FieldType == typeof(float))
                    {
                        f.SetValue(b, (float)v);
                    }
                    else
                    {
                        cfgNote.Append(name).Append("=REJECTED;");
                        continue;
                    }
                    cfgNote.Append(name).Append('=').Append(Convert.ToString(f.GetValue(b), inv)).Append(';');
                }
                // The hard-rock service copied its six values when the world was made.
                w.HardRock.Configure(b.workerHardStepPermille, b.workerHardCapPermille, b.workerHardRepayPermille, b.workerHardDebtCapPermille, b.workerHardSellMinPermille, b.workerHardSampleMinCells);
                w.ApplyAllStats();
            }

            private long Ms(double simTime)
            {
                double d = (simTime - t0) * 1000.0;
                return d <= 0.0 ? 0L : (long)Math.Round(d);
            }

            private void Row(double at, string name, int worker, int lvFrom, int lvTo, int tier, int qTier, long grams, long xpMilli, int salePoint, int rLevel, int rStage, long aux, string text)
            {
                RecruitmentService rec = w.Recruitment;
                ev.Append(Ms(at)).Append(',').Append(name).Append(',').Append(worker).Append(',').Append(lvFrom).Append(',').Append(lvTo).Append(',').Append(tier).Append(',').Append(qTier).Append(',')
                    .Append(grams).Append(',').Append(xpMilli).Append(',').Append(salePoint).Append(',').Append(rec.UnlockedStage).Append(',').Append(rLevel).Append(',').Append(rStage).Append(',')
                    .Append(rec.Pending.Count).Append(',').Append(rec.UnseenCount()).Append(',').Append(aux).Append(',').Append(text ?? "").Append('\n');
            }

            private void Grow(int id)
            {
                if (id < known.Length)
                { return; }
                int n = Math.Max(id + 1, known.Length * 2);
                Array.Resize(ref known, n);
                Array.Resize(ref worked, n);
                Array.Resize(ref late, n);
            }

            /// <summary>New workers since the last look: one hire row each, at the worker's own hire time.</summary>
            private void ScanHires(double now)
            {
                for (int i = 0; i < w.Crew.Workers.Count; i++)
                {
                    WorkerAgent a = w.Crew.Workers[i];
                    if (a.Id < 0)
                    { continue; }
                    Grow(a.Id);
                    if (known[a.Id])
                    { continue; }
                    known[a.Id] = true;
                    Row(Math.Min(now, a.HiredAt), late[a.Id] ? "late1_hire" : "hire", a.Id, a.StartLevel, a.Level, a.Tier, 0, 0, 0, -1, a.StartLevel, 0, (long)Math.Round(a.MineRate * 1000.0), null);
                }
            }

            /// <summary>The run loop calls this (LongRun every frame, the first-run shopper once a game second).</summary>
            public void Tick()
            {
                if (closed)
                { return; }
                double now = w.Clock.SimTime;
                if (!started)
                {
                    // Minute 0 is the first frame of the run loop, as in the run's own log (the set-up wait before it is not counted).
                    started = true;
                    double shift = now - t0;
                    t0 = now;
                    nextSample = now;
                    lastSample = now;
                    nextMinute = now;
                    for (int i = 0; i < lateAt.Length; i++)
                    {
                        lateAt[i] += shift;
                    }
                }
                if (now < nextSample)
                { return; }
                nextSample = now + 1.0;
                long dt = (long)Math.Round((now - lastSample) * 1000.0);
                lastSample = now;
                RunLate1(now);
                ScanHires(now);
                if (markSeen)
                {
                    RecruitmentService rec = w.Recruitment;
                    for (int i = 0; i < rec.Pending.Count; i++)
                    {
                        if (!rec.Pending[i].seen)
                        {
                            rec.MarkSeen(rec.Pending[i]);
                        }
                    }
                }
                for (int i = 0; i < w.Crew.Workers.Count; i++)
                {
                    WorkerAgent a = w.Crew.Workers[i];
                    if (a.Dismissed || a.Dismissing)
                    { continue; }
                    workerMs += dt;
                    if (a.State == WorkerState.Stuck)
                    {
                        stuckMs += dt;
                    }
                    else if (a.State == WorkerState.SearchingJob)
                    {
                        searchingMs += dt;
                    }
                    else if (a.State == WorkerState.Stopped)
                    {
                        stoppedMs += dt;
                    }
                    else if (a.State == WorkerState.Idle)
                    {
                        if (a.NoWorkReason != null && a.NoWorkStreak > 0)
                        {
                            noWorkMs += dt;
                        }
                        else
                        {
                            idleMs += dt;
                        }
                    }
                }
                HardRockService hr = w.HardRock;
                if (hr.LastOpenedAt != hardOpened)
                {
                    hardOpened = hr.LastOpenedAt;
                    hardToggles++;
                    Row(hardOpened, "power_sale_open", -1, 0, 0, 0, 0, 0, 0, -1, 0, 0, w.Upgrades.Level(HardRockService.PowerId), null);
                }
                if (hr.LastClosedAt != hardClosed)
                {
                    hardClosed = hr.LastClosedAt;
                    hardToggles++;
                    Row(hardClosed, "power_sale_close", -1, 0, 0, 0, 0, 0, 0, -1, 0, 0, w.Upgrades.Level(HardRockService.PowerId), null);
                }
                while (depthNext < depthMarks.Length && w.MaxMinedDepthCells / 100.0 >= depthMarks[depthNext])
                {
                    Row(now, "depth", -1, 0, 0, 0, 0, 0, 0, -1, 0, 0, (long)depthMarks[depthNext], null);
                    depthNext++;
                }
                if (now >= nextMinute)
                {
                    nextMinute += 60.0;
                    MinuteRow(now);
                    Flush();
                    if (minuteIndex % 10 == 0)
                    {
                        WriteSummary(false);
                    }
                    minuteIndex++;
                }
            }

            /// <summary>-dmLate1 (targets §4.4): at each time one stage 1 resume is made and hired with money given for exactly that.</summary>
            private void RunLate1(double now)
            {
                while (lateNext < lateAt.Length && now >= lateAt[lateNext])
                {
                    lateNext++;
                    RecruitmentService rec = w.Recruitment;
                    rec.Serial++;
                    Resume r = rec.Generate(rec.Serial, 0, now, 1);
                    rec.Pending.Add(r);
                    w.Wallet.Earn(w.HireCostOf(r));
                    WorkerAgent a = w.Hire(r);
                    if (a == null)
                    {
                        rec.Remove(r);
                        Row(now, "late1_refused", -1, 0, 0, 0, 0, 0, 0, -1, r.Level, r.Stage, (long)w.LastHireRefusal, null);
                        continue;
                    }
                    Grow(a.Id);
                    late[a.Id] = true;
                    lateHired++;
                }
            }

            private void MinuteRow(double now)
            {
                for (int i = 0; i < hist.Length; i++)
                {
                    hist[i] = 0;
                }
                for (int i = 0; i < queueByStage.Length; i++)
                {
                    queueByStage[i] = 0;
                }
                int crew = 0;
                int maxLevel = 0;
                long workerCells = 0;
                for (int i = 0; i < w.Crew.Workers.Count; i++)
                {
                    WorkerAgent a = w.Crew.Workers[i];
                    workerCells += a.LifetimeCellsMined;
                    if (a.Dismissed || a.Dismissing)
                    { continue; }
                    crew++;
                    if (a.Level > maxLevel)
                    {
                        maxLevel = a.Level;
                    }
                    hist[Math.Min(5, a.Level / 10)]++;
                }
                RecruitmentService rec = w.Recruitment;
                for (int i = 0; i < rec.Pending.Count; i++)
                {
                    queueByStage[Math.Max(1, Math.Min(6, rec.Pending[i].Stage))]++;
                }
                HardRockService hr = w.HardRock;
                min.Append(minuteIndex).Append(',').Append(crew).Append(',').Append(maxLevel);
                for (int i = 0; i < hist.Length; i++)
                {
                    min.Append(',').Append(hist[i]);
                }
                min.Append(',').Append(rec.UnlockedStage);
                for (int t = 1; t <= 6; t++)
                {
                    min.Append(',').Append(soldGrams[t]);
                }
                min.Append(',').Append(playerSoldGrams).Append(',').Append(levelUps).Append(',').Append(workerSales).Append(',').Append(playerSales).Append(',').Append(badTierSales).Append(',').Append(noPointSales).Append(',')
                    .Append(workerStrikes).Append(',').Append(w.CrewLevelBlockedStrikes).Append(',').Append(w.CrewLevelBlockedTotal).Append(',').Append(struckCells).Append(',').Append(workerCells).Append(',')
                    .Append(rec.Pending.Count).Append(',').Append(rec.UnseenCount());
                for (int s = 1; s <= 6; s++)
                {
                    min.Append(',').Append(queueByStage[s]);
                }
                min.Append(',').Append((long)Math.Round(rec.BlockedSeconds(now) * 1000.0)).Append(',').Append(idleMs).Append(',').Append(noWorkMs).Append(',').Append(noEligibleMs).Append(',').Append(stuckMs).Append(',')
                    .Append(searchingMs).Append(',').Append(stoppedMs).Append(',').Append(workerMs).Append(',').Append(rescues).Append(',').Append(rescuesJump).Append(',').Append(w.MaxMinedDepthCells).Append(',')
                    .Append(shaftToggles).Append(',').Append(hr.PlannedSwings).Append(',').Append((long)Math.Round(hr.ClippedSeconds * 1000.0)).Append(',')
                    .Append(hr.LastOpenedAt < 0 ? -1L : Ms(hr.LastOpenedAt)).Append(',').Append(hr.LastClosedAt < 0 ? -1L : Ms(hr.LastClosedAt)).Append(',').Append(hardToggles).Append(',').Append(hr.PowerForSale ? 1 : 0).Append(',')
                    .Append(w.Upgrades.Level("crew.power")).Append(',').Append(w.Upgrades.Level("crew.moveSpeed")).Append(',').Append(w.Upgrades.Level("crew.range")).Append(',').Append(w.Upgrades.Level("crew.backpack")).Append(',')
                    .Append(w.Upgrades.Level("crew.mineRate")).Append(',').Append(w.Upgrades.Level("crew.staminaRegen")).Append(',').Append(w.Wallet.LifetimeEarnedCents).Append(',').Append(w.Wallet.BalanceCents).Append('\n');
            }

            private void Flush()
            {
                if (ev.Length > 0)
                {
                    File.AppendAllText(Path.Combine(dir, "prog_events.csv"), ev.ToString());
                    ev.Length = 0;
                }
                if (min.Length > 0)
                {
                    File.AppendAllText(Path.Combine(dir, "prog_minute.csv"), min.ToString());
                    min.Length = 0;
                }
            }

            private static string Json(string s)
            {
                return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            }

            private void WriteSummary(bool final)
            {
                CultureInfo inv = CultureInfo.InvariantCulture;
                double now = w.Clock.SimTime;
                StringBuilder s = new StringBuilder();
                s.Append("{\n");
                s.Append("  \"final\": ").Append(final ? "true" : "false").Append(",\n");
                s.Append("  \"seed\": ").Append(w.Seed).Append(",\n");
                s.Append("  \"build\": ").Append(Json(GameBootstrap.Arg("-dmProgBuild"))).Append(",\n");
                s.Append("  \"scenario\": ").Append(Json(GameBootstrap.Arg("-dmAutoRun") != null ? "A" : "E")).Append(",\n");
                s.Append("  \"auto_mode\": ").Append(Json(GameBootstrap.Arg("-dmAutoMode"))).Append(",\n");
                s.Append("  \"strategy\": ").Append(Json(strategy)).Append(",\n");
                s.Append("  \"speed\": ").Append(Json(GameBootstrap.Arg("-dmAutoSpeed") ?? GameBootstrap.Arg("-dmRunSpeed"))).Append(",\n");
                s.Append("  \"fixed_step\": ").Append(GameBootstrap.FixedStep ? "true" : "false").Append(",\n");
                s.Append("  \"fixed_step_hz\": ").Append(GameBootstrap.FixedStepHz).Append(",\n");
                s.Append("  \"data_dir\": ").Append(Json(GameBootstrap.Arg("-dmDataDir"))).Append(",\n");
                s.Append("  \"balance_cfg\": ").Append(Json(cfgNote.ToString())).Append(",\n");
                s.Append("  \"auto_upgrades\": ").Append(Json(GameBootstrap.Arg("-dmAutoUpgrades"))).Append(",\n");
                s.Append("  \"late1\": ").Append(Json(GameBootstrap.Arg("-dmLate1"))).Append(",\n");
                s.Append("  \"late1_hired\": ").Append(lateHired).Append(",\n");
                s.Append("  \"mark_seen\": ").Append(markSeen ? "true" : "false").Append(",\n");
                s.Append("  \"hire_level_weight_permille\": ").Append(w.Recruitment.HireLevelCostWeightPermille).Append(",\n");
                s.Append("  \"t0_s\": ").Append(t0.ToString("0.000", inv)).Append(",\n");
                s.Append("  \"end_ms\": ").Append(Ms(now)).Append(",\n");
                s.Append("  \"crew\": ").Append(w.Crew.ActiveCount).Append(",\n");
                s.Append("  \"unlocked_stage\": ").Append(w.Recruitment.UnlockedStage).Append(",\n");
                s.Append("  \"front_depth_cm\": ").Append(w.MaxMinedDepthCells).Append(",\n");
                s.Append("  \"oil_reached_ms\": ").Append(w.OilFieldReachedAt < 0 ? -1L : Ms(w.OilFieldReachedAt)).Append(",\n");
                s.Append("  \"oil_sold_ms\": ").Append(w.OilFirstSoldAt < 0 ? -1L : Ms(w.OilFirstSoldAt)).Append(",\n");
                s.Append("  \"tier_first_sold_ms\": [");
                for (int t = 0; t < w.Progression.TierFirstSoldAt.Length; t++)
                {
                    double at = w.Progression.TierFirstSoldAt[t];
                    s.Append(t > 0 ? ", " : "").Append(at < 0 ? (long)at : Ms(at));
                }
                s.Append("],\n  \"tier_first_qualified_ms\": [");
                for (int t = 0; t < w.Progression.TierFirstQualifiedAt.Length; t++)
                {
                    double at = w.Progression.TierFirstQualifiedAt[t];
                    s.Append(t > 0 ? ", " : "").Append(at < 0 ? (long)at : Ms(at));
                }
                s.Append("],\n");
                s.Append("  \"worker_sales\": ").Append(workerSales).Append(",\n");
                s.Append("  \"player_sales\": ").Append(playerSales).Append(",\n");
                s.Append("  \"bad_tier_sales\": ").Append(badTierSales).Append(",\n");
                s.Append("  \"no_point_sales\": ").Append(noPointSales).Append(",\n");
                s.Append("  \"worker_strikes\": ").Append(workerStrikes).Append(",\n");
                s.Append("  \"level_blocked_strikes\": ").Append(w.CrewLevelBlockedStrikes).Append(",\n");
                s.Append("  \"level_blocked_cells\": ").Append(w.CrewLevelBlockedTotal).Append(",\n");
                s.Append("  \"rescues\": ").Append(rescues).Append(",\n");
                s.Append("  \"rescues_jump\": ").Append(rescuesJump).Append(",\n");
                s.Append("  \"hr_planned_swings\": ").Append(w.HardRock.PlannedSwings).Append(",\n");
                s.Append("  \"hr_clipped_ms\": ").Append((long)Math.Round(w.HardRock.ClippedSeconds * 1000.0)).Append(",\n");
                s.Append("  \"hr_last_opened_ms\": ").Append(w.HardRock.LastOpenedAt < 0 ? -1L : Ms(w.HardRock.LastOpenedAt)).Append(",\n");
                s.Append("  \"hr_last_closed_ms\": ").Append(w.HardRock.LastClosedAt < 0 ? -1L : Ms(w.HardRock.LastClosedAt)).Append(",\n");
                s.Append("  \"queue_blocked_ms\": ").Append((long)Math.Round(w.Recruitment.BlockedSeconds(now) * 1000.0)).Append(",\n");
                s.Append("  \"earned_cents\": ").Append(Json(w.Wallet.LifetimeEarnedCents.ToString())).Append("\n}\n");
                File.WriteAllText(Path.Combine(dir, "prog_summary.json"), s.ToString());
            }

            /// <summary>End of the run (also on quit): last rows, the workers' end state and the final summary.</summary>
            public void Close()
            {
                if (closed)
                { return; }
                closed = true;
                double now = w.Clock.SimTime;
                ScanHires(now);
                MinuteRow(now);
                for (int i = 0; i < w.Crew.Workers.Count; i++)
                {
                    WorkerAgent a = w.Crew.Workers[i];
                    Row(now, "end_worker", a.Id, a.StartLevel, a.Level, a.Tier, 0, a.SoldGrams, a.EarnedXpMilli, -1, 0, 0, Ms(a.HiredAt), a.Dismissed || a.Dismissing ? "dismissed" : a.State.ToString());
                }
                Flush();
                WriteSummary(true);
                w.Sold -= OnSold;
                w.Struck -= OnStruck;
                w.Progression.LevelUp -= OnLevelUp;
                w.Progression.FirstTierSale -= OnFirstTierSale;
                w.Recruitment.ResumeArrived -= OnResumeArrived;
                w.Recruitment.ResumeSeen -= OnResumeSeen;
                w.Recruitment.ResumeEvicted -= OnResumeEvicted;
                w.Recruitment.StageUnlocked -= OnStageUnlocked;
                w.Recruitment.BlockedChanged -= OnBlockedChanged;
                w.Crew.WorkerRescued -= OnRescued;
                w.Crew.WorkerDismissed -= OnDismissed;
            }

            private void OnSold(Agent a, SaleReceipt r, Facility f)
            {
                if (r == null || r.CellsSold <= 0)
                { return; }
                double now = w.Clock.SimTime;
                WorkerAgent wa = a as WorkerAgent;
                ProgressionRules rules = w.Defs.Progression;
                if (wa == null)
                {
                    playerSales++;
                    playerSoldGrams += r.GramsSold;
                    int top = 0;
                    for (int i = 0; i < r.Lines.Count; i++)
                    {
                        byte tier = rules.TierOf(r.Lines[i].Key);
                        if (r.Lines[i].Value > 0 && tier != ProgressionRules.NeverTier && tier > top)
                        {
                            top = tier;
                        }
                    }
                    Row(now, "player_sale", -1, 0, 0, top, 0, r.GramsSold, 0, f != null ? f.id : -1, 0, 0, 0, null);
                    return;
                }
                workerSales++;
                for (int i = 0; i < r.Lines.Count; i++)
                {
                    byte tier = rules.TierOf(r.Lines[i].Key);
                    if (r.Lines[i].Value > 0 && tier != ProgressionRules.NeverTier && tier < soldGrams.Length)
                    {
                        soldGrams[tier] += r.Lines[i].Value * rules.MassOf(r.Lines[i].Key);
                    }
                }
                SaleXp sx = w.Progression.LastSale;
                // A tier above what the level before the sale allows cannot have been mined by right (levels only rise).
                bool bad = sx.MaxTierSold > rules.TierOfLevel(sx.LevelFrom);
                if (bad)
                {
                    badTierSales++;
                }
                if (f == null)
                {
                    noPointSales++;
                }
                Grow(wa.Id);
                Row(now, "sale", wa.Id, sx.LevelFrom, sx.LevelTo, sx.MaxTierSold, sx.MaxQualifiedTier, sx.Grams, sx.XpMilli, f != null ? f.id : -1, 0, 0, bad ? 1 : 0, null);
            }

            private void OnStruck(Agent a, MiningShape shape, StrikeResult r)
            {
                if (a.IsPlayer || r == null)
                { return; }
                workerStrikes++;
                if (r.Removed <= 0)
                { return; }
                struckCells += r.Removed;
                WorkerAgent wa = a as WorkerAgent;
                if (wa == null)
                { return; }
                Grow(wa.Id);
                double now = w.Clock.SimTime;
                if (!worked[wa.Id])
                {
                    worked[wa.Id] = true;
                    Row(now, "first_work", wa.Id, wa.StartLevel, wa.Level, wa.Tier, 0, 0, 0, -1, 0, 0, (long)Math.Round((now - wa.HiredAt) * 1000.0), null);
                }
                if (minedTiersLeft > 0)
                {
                    ProgressionRules rules = w.Defs.Progression;
                    for (int m = 1; m < r.ByMaterial.Length; m++)
                    {
                        if (r.ByMaterial[m] <= 0)
                        { continue; }
                        byte tier = rules.TierOf((byte)m);
                        if (tier == ProgressionRules.NeverTier || tier >= minedTier.Length || minedTier[tier])
                        { continue; }
                        minedTier[tier] = true;
                        minedTiersLeft--;
                        Row(now, "first_mined", wa.Id, wa.StartLevel, wa.Level, tier, 0, 0, 0, -1, 0, 0, r.MinCellY < 0 ? -r.MinCellY : 0, w.Defs.Materials.Get((byte)m) != null ? w.Defs.Materials.Get((byte)m).Key : null);
                    }
                }
            }

            private void OnLevelUp(WorkerAgent a, int from, int to)
            {
                levelUps++;
                Row(w.Clock.SimTime, "level_up", a.Id, from, to, a.Tier, 0, 0, 0, -1, 0, 0, a.StartLevel, null);
            }

            private void OnFirstTierSale(int tier, WorkerAgent a, bool qualified)
            {
                Row(w.Clock.SimTime, qualified ? "tier_qualified" : "tier_sold", a != null ? a.Id : -1, a != null ? a.StartLevel : 0, a != null ? a.Level : 0, tier, qualified ? tier : 0, 0, 0, -1, 0, 0, 0, null);
            }

            private void OnResumeArrived(Resume r)
            {
                Row(w.Clock.SimTime, "resume_gen", -1, 0, 0, 0, 0, 0, 0, -1, r.Level, r.Stage, r.serial, null);
            }

            private void OnResumeSeen(Resume r)
            {
                Row(w.Clock.SimTime, "resume_seen", -1, 0, 0, 0, 0, 0, 0, -1, r.Level, r.Stage, r.serial, null);
            }

            private void OnResumeEvicted(Resume r)
            {
                Row(w.Clock.SimTime, "resume_evict", -1, 0, 0, 0, 0, 0, 0, -1, r.Level, r.Stage, r.serial, null);
            }

            private void OnStageUnlocked(int from, int to)
            {
                // aux: when the next resume was already due at this moment (targets §3 resume2 delay).
                double next = w.Recruitment.NextResumeAt;
                Row(w.Clock.SimTime, "unlock", -1, from, to, 0, 0, 0, 0, -1, 0, to, next > 1e17 ? -1L : Ms(next), null);
            }

            private void OnBlockedChanged(bool on)
            {
                Row(w.Clock.SimTime, on ? "queue_full_on" : "queue_full_off", -1, 0, 0, 0, 0, 0, 0, -1, 0, 0, 0, null);
            }

            private void OnRescued(WorkerAgent a, string reason)
            {
                rescues++;
                bool jump = reason != null && reason.IndexOf("jump", StringComparison.OrdinalIgnoreCase) >= 0;
                if (jump)
                {
                    rescuesJump++;
                }
                Row(w.Clock.SimTime, "rescue", a.Id, a.StartLevel, a.Level, a.Tier, 0, 0, 0, -1, 0, 0, jump ? 1 : 0, reason != null ? reason.Replace(',', ';') : null);
            }

            private void OnDismissed(WorkerAgent a)
            {
                Row(w.Clock.SimTime, "dismiss", a.Id, a.StartLevel, a.Level, a.Tier, 0, a.SoldGrams, a.EarnedXpMilli, -1, 0, 0, 0, null);
            }
        }
    }
}
