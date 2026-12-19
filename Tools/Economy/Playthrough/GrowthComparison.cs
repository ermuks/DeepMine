using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeepMine
{
    // Playthrough <new folder> <seed> --growth. Controlled office decisions,
    // separate from the novice campaign. No live saves or player input.
    internal static class GrowthComparison
    {
        const int Hz = 60, Seconds = 120, Early = 30;
        static readonly JsonSerializerOptions Fields = new() {
            IncludeFields = true, IgnoreReadOnlyProperties = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        // Normalized XP bundles keep every allocation on whole servings. The
        // same inventory and wallet are available in every arm. Promotion
        // fees and parts actually consumed are reported separately.
        static int Food => Enumerable.Range(0, SupplyCatalog.FoodCount)
            .First(i => SupplyCatalog.FoodXp(i) == 50);

        record Scenario(int Stage, int People, int Xp, long Budget, int Range, int Pack, bool Carts, bool Mixed = false)
        {
            // Each quartet has a driver in slot zero. Cycling over three stars
            // gives one driver and three ordinary miners of each starting rank.
            public int InitialStars(int index) => Mixed ? 1 + index % 3 : 1;
            public string RosterKind => Mixed ? "mixed123" : "oneStar";
        }
        static readonly Scenario[] Cases = {
            new(4, 4, 800, 5_000_000, 1, 0, false),
            new(4, 4, 1600, 5_000_000, 1, 0, false),
            new(6, 8, 5900, 600_000_000, 3, 1, false),
            new(6, 8, 6000, 600_000_000, 3, 1, false),
            new(6, 8, 6100, 600_000_000, 3, 1, false),
            new(9, 12, 11000, 200_000_000_000, 6, 2, true),
            new(9, 12, 12000, 200_000_000_000, 6, 2, true),
            new(9, 12, 13000, 200_000_000_000, 6, 2, true),
            new(9, 12, 12000, 200_000_000_000, 6, 2, true, Mixed: true)
        };

        static GameWorld World(GameDefinitions defs, ulong seed)
        {
            var w = new GameWorld(defs, seed);
            w.Terrain.UseBackgroundThreads = false;
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
            return w;
        }

        static byte[] Office(GameDefinitions defs, ulong seed, Scenario s)
        {
            var w = World(defs, seed);
            w.NewGame();
            int previous = s.Stage - 1;
            w.RestoreStage(previous, true, 540, -(long)(w.StageDepthOf(previous) * WorldConstants.CellsPerMeter), 0);
            w.StageUnlocked = s.Stage;
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Upgrades.SetLevel("crew.range", s.Range);
            w.Upgrades.SetLevel("crew.backpack", s.Pack);
            w.Wallet.Earn(s.Budget);
            // Keep distinct identities and spawn slots, but block variation
            // in starting attributes with one real roll per seed.
            Resume exemplar = null;
            for (int i = 0; i < s.People; ++i)
            {
                var r = w.Recruitment.Generate(++w.Recruitment.Serial, 0, 0);
                exemplar ??= r;
                r.skill = exemplar.skill;
                r.level = exemplar.level;
                r.mineRate = exemplar.mineRate;
                r.moveKmh = exemplar.moveKmh;
                r.maxStamina = exemplar.maxStamina;
                var worker = w.Crew.Spawn(r, 0);
                worker.Stars = s.InitialStars(i);
                w.ApplyWorkerStats(worker);
                worker.Stamina = worker.MaxStamina;
            }
            if (!w.AddSupply(Food, s.Xp / SupplyCatalog.FoodXp(Food)))
                throw new InvalidOperationException("Cannot provision XP bundle");
            foreach (int offset in new[] { 0, 1, 4 })
            {
                int id = SupplyCatalog.FoodCount + offset;
                if (!w.AddSupply(id, 50) || !w.UseSupply(id, 50))
                    throw new InvalidOperationException("Cannot prepare workshop stock");
            }
            if (s.Carts)
                for (int i = 0; i < s.People; i += 4)
                    if (!w.MakeGear(w.Crew.Workers[i], StaffGear.Cart))
                        throw new InvalidOperationException("Cannot prepare matching carts");
            return JsonSerializer.SerializeToUtf8Bytes(SaveSystem.Capture(w, null), Fields);
        }

        static int Feed(GameWorld w, int[] recipients)
        {
            int food = Food, available = w.SupplyCount(food), promotions = 0;
            for (int i = 0; i < recipients.Length; ++i)
            {
                var a = w.Crew.Workers[recipients[i]];
                int left = available / recipients.Length + (i < available % recipients.Length ? 1 : 0);
                while (left > 0)
                {
                    int count = Math.Min(w.FeedLimit(a, food), left);
                    if (count <= 0 || !w.FeedWorker(a, food, count))
                        throw new InvalidOperationException($"Blocked feed at {a.Stars} stars, {a.StarXp} XP");
                    left -= count;
                    if (a.Stars < GameWorld.TopStars && w.CanPromote(a))
                    {
                        if (!w.Promote(a, w.PromotionCost(a)))
                            throw new InvalidOperationException("Promotion payment rejected");
                        promotions++;
                    }
                }
            }
            if (recipients.Length > 0 && w.SupplyCount(food) != 0)
                throw new InvalidOperationException("Different amounts of food invested");
            return promotions;
        }

        static int[] Roster(GameWorld w, bool minersOnly)
        {
            var workers = w.Crew.Workers;
            return Enumerable.Range(0, workers.Count).Where(i => !minersOnly ||
                (!workers[i].IsPorter && !workers[i].IsCartDriver)).ToArray();
        }

        static void Compare(GameDefinitions defs, ulong seed, Scenario scenario, StreamWriter file)
        {
            byte[] snapshot = Office(defs, seed, scenario);
            int[] miners = null;
            BigInteger baseGross = 0;
            foreach (string policy in new[] { "hold", "one", "two", "miners", "all" })
            {
                var w = World(defs, seed);
                SaveSystem.Apply(w, JsonSerializer.Deserialize<SaveData>(snapshot, Fields));
                if (w.StagePhase != StagePhase.Hub || w.Crew.Count != scenario.People ||
                    w.SupplyCount(Food) * SupplyCatalog.FoodXp(Food) != scenario.Xp ||
                    w.Crew.Workers.Where((a,i) => a.Stars != scenario.InitialStars(i) || a.StarXp != 0).Any())
                    throw new InvalidOperationException("Bad initial roster or stock");
                int[] recipients = policy switch
                {
                    "hold" => Array.Empty<int>(), "one" => miners.Take(1).ToArray(),
                    "two" => miners.Take(2).ToArray(), "miners" => miners, _ => Roster(w, false)
                };
                var wallet = w.Wallet.BalanceCents;
                int iron = w.GearStock(0), copper = w.GearStock(1), crystal = w.GearStock(2);
                int promotions = Feed(w, recipients);
                int spentXp = scenario.Xp - w.SupplyCount(Food) * SupplyCatalog.FoodXp(Food);
                BigInteger cost = wallet - w.Wallet.BalanceCents;
                iron -= w.GearStock(0);
                copper -= w.GearStock(1);
                crystal -= w.GearStock(2);
                if (cost < 0 || cost > wallet || iron < 0 || copper < 0 || crystal < 0)
                    throw new InvalidOperationException("Invalid investment");
                BigInteger paid = 0;
                long sold = 0;
                int deliveries = 0;
                w.Sold += (a, receipt, post) => {
                    if (a.IsPlayer) throw new InvalidOperationException("Unexpected player sale");
                    sold += receipt.GramsSold;
                    paid += receipt.TotalCents;
                    deliveries++;
                };
                if (!w.StartDispatch() || w.StageNumber != scenario.Stage || !w.DispatchOnly ||
                    w.StageDeepMeters != w.StageBaseDepth ||
                    w.Crew.ActiveCarts != (scenario.Carts ? scenario.People / 4 : 0))
                    throw new InvalidOperationException("Mismatched starting stage or gear");
                var roles = Roster(w, true);
                // Select before the first tick, rotate slots across seeds.
                // This prevents picking winners after seeing the control arm.
                if (miners == null)
                {
                    int offset = (int)((seed ^ (seed >> 8)) % (ulong)roles.Length);
                    // Stable tie-break for equally fast workers. On a mixed
                    // team the visible starting mine rate decides priority.
                    miners = roles.Skip(offset).Concat(roles.Take(offset))
                        .OrderByDescending(i => w.Crew.Workers[i].MineRate).ToArray();
                    if (scenario.Mixed && miners.Take(2).Any(i => scenario.InitialStars(i) != 3))
                        throw new InvalidOperationException("Expected the two best available miners");
                }
                if (!roles.SequenceEqual(miners.OrderBy(i => i)))
                    throw new InvalidOperationException("Role allocation changed");
                var people = w.Crew.Workers;
                int stars = people.Max(a => a.Stars);
                int grade = people.Where(a => a.Stars == stars).Max(a => w.Grade(a));
                float rate = people.Max(a => a.MineRate);
                int carriers = w.CrewCarrierCount, carts = w.Crew.ActiveCarts;
                double start = w.StageBaseDepth;
                int frames = 0, clear = -1;
                void Until(int seconds)
                {
                    while (frames < seconds * Hz && w.StagePhase == StagePhase.Running)
                    {
                        w.Tick(1f / Hz);
                        ++frames;
                        if (clear < 0 && w.StageCleared) clear = frames;
                    }
                }
                Until(Early);
                double earlyDepth = w.StageDeepMeters - start;
                BigInteger earlyPaid = paid;
                long earlySold = sold;
                Until(Seconds);
                double depth = w.StageDeepMeters - start;
                BigInteger fieldPaid = paid;
                long fieldSold = sold;
                int close = 0;
                if (w.StagePhase == StagePhase.Running) w.RequestStageEnd();
                while (w.StagePhase == StagePhase.Running && close < 10 * Hz)
                {
                    w.Tick(1f / Hz);
                    ++close;
                }
                if (w.StagePhase != StagePhase.Hub || w.LoadedBags != 0 ||
                    w.Player.LifetimeStrikes != 0 || w.DynamiteBlasts != 0 || people.Count != scenario.People)
                    throw new InvalidOperationException("Unexpected player activity or incomplete settlement");
                BigInteger gross = w.Wallet.BalanceCents - wallet + cost;
                if (policy == "hold") baseGross = gross;
                double scale = 1000.0 * Math.Max(1, w.Stage.valueDivisor);
                var best = people.OrderByDescending(a => a.ShiftMinedGrams).First();
                var target = people[miners[0]];
                long total = people.Sum(a => a.ShiftMinedGrams);
                double distance = people.Sum(a => a.Motor.DistanceTravelled);
                int relays = w.CrewRelayCount;
                string ids = string.Join("|", recipients.Select(i => people[i].Id));
                file.WriteLine(FormattableString.Invariant($"{seed},{scenario.Stage},{scenario.People},{scenario.Xp},{policy},{ids},{spentXp},{wallet},{cost},{iron},{copper},{crystal},{promotions},{stars},{grade},{rate:F4},{carriers},{carts},{start:F2},{frames/(double)Hz:F3},{earlyDepth:F2},{earlyPaid},{earlySold/scale:F3},{depth:F2},{(clear<0 ? -1 : clear/(double)Hz):F3},{fieldPaid},{fieldSold/scale:F3},{close/(double)Hz:F3},{paid},{gross-paid},{gross},{gross-cost},{gross-baseGross},{gross-cost-baseGross},{w.Wallet.BalanceCents},{sold/scale:F3},{deliveries},{total/scale:F3},{best.Id},{best.ShiftMinedGrams/scale:F3},{target.Id},{target.ShiftMinedGrams/scale:F3},{distance:F2},{relays},{w.RelicCount},{scenario.RosterKind},{scenario.InitialStars(miners[0])}"));
                Console.WriteLine(FormattableString.Invariant($"S{scenario.Stage} {scenario.RosterKind} xp={spentXp} {policy} cost={cost} gross={gross} kg={sold/scale:F2} topKg={best.ShiftMinedGrams/scale:F2} depth={depth:F2}m"));
            }
        }

        public static int Measure(GameDefinitions defs, ulong seed, string output)
        {
            Directory.CreateDirectory(output);
            using var file = new StreamWriter(File.Open(Path.Combine(output, "growth.csv"),
                FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
            file.WriteLine("seed,stage,crew,budgetXp,policy,workerIds,spentXp,walletCents,costCents,iron,copper,crystal,promotions,highestStars,highestGrade,maxRate,carriers,carts,startM,activeSec,depth30M,paid30Cents,sold30Kg,depth120M,clearSec,paid120Cents,sold120Kg,closeSec,receiptsCents,otherCents,grossCents,netCents,deltaCents,deltaNetCents,endWalletCents,soldKg,sales,minedKg,topId,topKg,focusId,focusKg,walkedM,relays,relics,roster,focusStartStars");
            foreach (var s in Cases) Compare(defs, seed, s, file);
            int total = Cases.Length * 5;
            using var report = File.Open(Path.Combine(output, "result.json"), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(report, new { status = "passed", total, passed = total, failed = 0, seed,
                seconds = Seconds, earlySeconds = Early, foodId = Food, foodXp = SupplyCatalog.FoodXp(Food) });
            return 0;
        }
    }
}
