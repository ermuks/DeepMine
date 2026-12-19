using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeepMine
{
    // A paired experiment at a real, affordable office decision. No game or
    // user-save files are read. Frozen snapshots include the pending offers,
    // mined terrain, staff, equipment, relics and current stage progress.
    internal sealed class MarginalProbe : IDisposable
    {
        private const int Hz = 60;
        private const int Duration = 120;
        private readonly ulong seed;
        private readonly StreamWriter csv;
        private readonly Dictionary<int, (int shift, int count)> visited = new();
        private static readonly JsonSerializerOptions Fields = new()
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };
        private static readonly StaffStat[] Cycle =
            { StaffStat.Mining, StaffStat.Capacity, StaffStat.Stamina, StaffStat.Walk, StaffStat.Climb };

        internal MarginalProbe(string output, ulong seed)
        {
            this.seed = seed;
            csv = new StreamWriter(File.Open(Path.Combine(output, "marginal.csv"),
                FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
            csv.WriteLine("seed,shift,owned,choice,officeStage,stage,fromM,goalM,actualCrew,carriers,order,wedgeRank,lanternRank,applicant,hireCents,walletCents,costCents,purchases,levels,crew60Cents,depth60M,crew120Cents,depth120M,returnSec,crewCents,depthM,clearSec,sales,grams,autoCents,otherCents,deltaCents,netCents,roi,deltaM,netWalletCents");
        }

        public void Dispose() => csv.Dispose();

        private static WorkerAgent BestLesson(GameWorld w, StaffStat stat, long budget, out long quote)
        {
            // Decide from the current card only. Never pick a worker based on a
            // trial's future income. Equal percentage gains prefer the cheaper quote.
            double best = 0;
            WorkerAgent chosen = null;
            quote = 0;
            foreach (var a in w.Crew.Workers)
            {
                long cost = w.StaffPrice(a, stat);
                if (cost <= 0 || cost > budget) continue;
                double value = (w.StaffValue(a, stat, true) - w.StaffValue(a, stat)) / cost;
                if (value <= best) continue;
                chosen = a;
                best = value;
                quote = cost;
            }
            return chosen;
        }

        private sealed class Trial
        {
            public string Choice, Levels;
            public long Cost, Grams;
            public int Purchases, Sales;
            public int Stage, Crew, Carriers;
            public double From, Goal, Depth60, Depth120, Depth, Return, Clear = -1;
            public BigInteger Cash60, Cash120, Cash, Auto, Other;
            public CrewOrder Order;
        }

        // One rank of mining for an individual, or repeated ranks distributed
        // among the original staff under the same spending ceiling as a hire.
        // Never top up savings to force a purchase or round up to the next rank.
        private static void Train(GameWorld w, Trial trial, long budget, bool single)
        {
            var bought = new List<string>();
            bool any;
            do
            {
                any = false;
                foreach (var stat in Cycle)
                {
                    var worker = BestLesson(w, stat, budget - trial.Cost, out long price);
                    if (worker != null)
                    {
                        if (!w.TrainStaff(worker, stat, price))
                            throw new InvalidOperationException("Staff quote changed in a frozen office");
                        trial.Cost += price;
                        bought.Add($"{worker.Resume.serial}:{stat}:{w.StaffLevel(worker, stat)}");
                        any = true;
                    }
                    if (single) break;
                }
            } while (!single && any);
            trial.Levels = string.Join("|", bought);
            trial.Purchases = bought.Count;
        }

        private static void Measure(GameWorld w, Trial result)
        {
            // The boss stays at the post. Preserve the passive upgrades and
            // timed auto launch but count only deposits credited to employees.
            // Finish with the normal return so half-filled bags are settled too.
            var before = w.Wallet.BalanceCents;
            w.AutoMiningPaid += (x, y, r) => result.Auto += r.TotalCents;
            w.Sold += (a, r, f) =>
            {
                if (a.IsPlayer || r.CellsSold == 0) return;
                result.Cash += r.TotalCents;
                result.Sales++;
                result.Grams += r.GramsSold;
            };
            w.StartStage();
            if (w.StagePhase != StagePhase.Running) throw new InvalidOperationException("Probe failed to start");
            result.Stage = w.StageNumber;
            result.Goal = w.StageGoalDepth;
            result.From = w.StageDeepMeters;
            result.Crew = w.Crew.Count;
            result.Order = w.CrewOrderNow;
            result.Carriers = w.CrewCarrierCount;
            void Step(int frame)
            {
                w.Tick(1f / Hz);
                if (w.StageCleared && result.Clear < 0) result.Clear = frame / (double)Hz;
            }
            for (int frame = 1; frame <= Duration * Hz; ++frame)
            {
                if (w.StagePhase != StagePhase.Running) throw new InvalidOperationException("Probe ended early");
                Step(frame);
                if (frame == 60 * Hz)
                {
                    result.Cash60 = result.Cash;
                    result.Depth60 = w.StageDeepMeters;
                }
            }
            result.Cash120 = result.Cash;
            result.Depth120 = w.StageDeepMeters;
            w.RequestStageEnd();
            int returns = 0;
            while (w.StagePhase == StagePhase.Running && returns < 180 * Hz)
                Step(Duration * Hz + ++returns);
            if (w.StagePhase != StagePhase.Hub || w.LoadedBags != 0 || w.Player.LifetimeStrikes != 0)
                throw new InvalidOperationException("Incomplete or non-matched return");
            result.Return = returns / (double)Hz;
            result.Depth = w.StageDeepMeters;
            result.Other = w.Wallet.BalanceCents - before - result.Cash - result.Auto;
        }

        internal void Observe(GameWorld live, int shift, Resume candidate = null)
        {
            if (live.StagePhase != StagePhase.Hub || live.Seed != seed)
                throw new InvalidOperationException("Probe requires an office checkpoint in the same world");
            int n = live.Crew.Count;
            if (n < 1 || (n > 8 && n != 10 && n != 12 && n != 15) ||
                live.WorkerRoom(null) == 0 || live.GoalReached || live.LoadedBags != 0) return;
            if (visited.TryGetValue(n, out var visit) && (visit.shift == shift || visit.count >= 2)) return;
            candidate ??= live.Recruitment.Pending.Find(r => live.Wallet.CanAfford(live.HireCostOf(r)));
            if (candidate == null || !live.Recruitment.Pending.Contains(candidate)) return;
            long hire = live.HireCostOf(candidate);
            var wallet = live.Wallet.BalanceCents;
            if (hire <= 0 || !live.Wallet.CanAfford(hire)) return;

            // Capture returns references to a few world objects. Deserialize a
            // separate graph for each trial to prevent shared mutable state.
            byte[] snap = JsonSerializer.SerializeToUtf8Bytes(SaveSystem.Capture(live, null), Fields);
            var results = new List<Trial>();
            foreach (string choice in new[] { "hold", "hire", "mine", "bundle" })
            {
                var w = new GameWorld(live.Defs, seed);
                w.Terrain.UseBackgroundThreads = false;
                w.Paths.StepBudget = PathScheduler.GameStepBudget;
                w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
                SaveSystem.Apply(w, JsonSerializer.Deserialize<SaveData>(snap, Fields));
                var offer = w.Recruitment.Pending.Find(r => r.serial == candidate.serial);
                if (offer == null || w.HireCostOf(offer) != hire || w.Crew.Count != n ||
                    w.StagePhase != StagePhase.Hub || w.StageDeepCellY != live.StageDeepCellY ||
                    w.Wallet.BalanceCents != wallet || w.StageNumber != live.StageNumber ||
                    w.WorkerRoom(null) != live.WorkerRoom(null) || w.WedgeRank != live.WedgeRank || w.LanternRank != live.LanternRank)
                    throw new InvalidOperationException($"Snapshot mismatch during {choice} at crew {n}");
                var result = new Trial { Choice = choice };
                if (choice == "hire")
                {
                    if (w.Hire(offer, null, hire) == null)
                        throw new InvalidOperationException("Offered hire refused: " + w.LastHireRefusal);
                    result.Cost = hire;
                    result.Purchases = 1;
                }
                if (choice == "mine" || choice == "bundle")
                {
                    Train(w, result, choice == "mine" ? (long)BigInteger.Min(long.MaxValue, wallet) : hire, choice == "mine");
                    if (result.Purchases == 0) continue;
                }
                if (wallet - w.Wallet.BalanceCents != result.Cost)
                    throw new InvalidOperationException("Probe was charged a different price");
                Measure(w, result);
                results.Add(result);
            }
            if (live.Wallet.BalanceCents != wallet || live.Crew.Count != n || live.StagePhase != StagePhase.Hub)
                throw new InvalidOperationException("Experiment changed its source");
            var baseline = results[0];
            foreach (var r in results)
            {
                BigInteger delta = r.Cash - baseline.Cash;
                BigInteger net = delta - r.Cost;
                BigInteger netWallet = net + (r.Auto - baseline.Auto) + (r.Other - baseline.Other);
                // roi = incremental worker receipts / cost. The point of cost
                // recovery is one. The hold arm has no defined ratio.
                string roi = r.Cost == 0 ? "" : ((double)delta / r.Cost).ToString("G12", CultureInfo.InvariantCulture);
                csv.WriteLine(FormattableString.Invariant($"{seed},{shift},{n},{r.Choice},{live.StageNumber},{r.Stage},{r.From:F2},{r.Goal:F2},{r.Crew},{r.Carriers},{r.Order},{live.WedgeRank},{live.LanternRank},{candidate.serial},{hire},{wallet},{r.Cost},{r.Purchases},{r.Levels},{r.Cash60},{r.Depth60:F2},{r.Cash120},{r.Depth120:F2},{r.Return:F3},{r.Cash},{r.Depth:F2},{r.Clear:F3},{r.Sales},{r.Grams},{r.Auto},{r.Other},{delta},{net},{roi},{r.Depth - baseline.Depth:F2},{netWallet}"));
            }
            visited[n] = (shift, visit.count + 1);
        }
    }
}
