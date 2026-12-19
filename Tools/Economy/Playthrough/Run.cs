using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;

namespace DeepMine
{
    // Usage: Playthrough <new output folder> [seed] [last stage] [data directory] [--shaft] [--no-orders] [--novice [--marginal | --promotions]].
    // Must start in the repository root. No saves or game settings are read or written.
    public static class Run
    {
        const int Hz = 60;
        static GameWorld w;
        static ShopPilot shop;
        static BigInteger player, crew, auto, vein, heart, preHeart;
        static int sales, fieldSales, crewSales, blasts, veinPayouts;
        static long paidVeinCells;

        static void RecordIncome(SaleReceipt receipt)
        {
            // Only sales made before discovery receive the retroactive payment.
            // Later sales already include the Heart in the game's multiplier.
            if (!w.HasRelic(RelicCatalog.Heart)) preHeart += receipt.TotalCents;
        }

        static void VeinPaid(double x, double y, SaleReceipt receipt)
        {
            if (receipt.CellsSold <= 0 || receipt.TotalCents < 0)
                throw new InvalidOperationException("Invalid vein receipt");
            RecordIncome(receipt);
            vein += receipt.TotalCents;
            paidVeinCells += receipt.CellsSold;
            veinPayouts++;
        }

        static void Sold(Agent a, SaleReceipt receipt, Facility f)
        {
            if (receipt.CellsSold == 0) return;
            RecordIncome(receipt);
            if (!a.IsPlayer) { crew += receipt.TotalCents; crewSales++; return; }
            if (f == null) fieldSales++;
            player += receipt.TotalCents;
            sales++;
        }

        static int L(string key) => w.Upgrades.Level(key);

        public static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string output = args[0];
            bool hasDir = args.Length > 3 && !args[3].StartsWith("--", StringComparison.Ordinal);
            string dir = hasDir ? args[3] : "Assets/DeepMinePrototype/Data";
            for (int i = hasDir ? 4 : 3; i < args.Length; i++)
                if (args[i] != "--shaft" && args[i] != "--no-orders" &&
                    args[i] != "--novice" && args[i] != "--marginal" && args[i] != "--promotions")
                    throw new ArgumentException("Unknown campaign option " + args[i]);
            string Read(string name) => File.ReadAllText(Path.Combine(dir, name + ".json"));
            var defs = GameDefinitions.FromJson(Read("Balance"), File.ReadAllText("Assets/DeepMinePrototype/Art/MaterialCatalog.json"),
                Read("Tools"), Read("Upgrades"), Read("WorldGen"), Read("Recruitment"), Read("ResumeData"), Read("Dialogue"),
                Read("Localization"), Read("Progression"));
            ulong seed = args.Length >= 2 ? ulong.Parse(args[1]) : (ulong)defs.Balance.defaultWorldSeed;
            if (args.Length > 2 && (args[2] == "--continuous-crew" || args[2] == "--continuous-join"))
                return ContinuousPilot.Measure(defs, seed, output, args[2] == "--continuous-join");
            if (args.Length > 2 && args[2] == "--growth") return GrowthComparison.Measure(defs, seed, output);
            if (args.Length > 2 && args[2] == "--crew") return CrewDrill.Measure(defs, seed, output);
            int last = args.Length >= 3 ? int.Parse(args[2]) : 14;
            Directory.CreateDirectory(output);
            using var file = new StreamWriter(File.Open(Path.Combine(output,"shifts.csv"),FileMode.CreateNew,FileAccess.Write,FileShare.Read)) { AutoFlush = true };
            file.WriteLine("stage,goal,shift,depth,simSec,speed,playSec,crew,blasts,playerCents,autoCents,crewCents,sales,crewSales,feeCents,skills,hires,shopCents,balanceCents,nextSpeed,nextCrew,range,pack,crewRange,crewPack,radius,interval,reason,elapsed,upkeepCents,relics,entered,heartCents,heartOwned,startDepth,picks,finds,chains,collapses,extraCells,samples,tiles,roads,stations,hauls,haulMeters,carriers,relays,rallies,hatches,clearSec,well,litres,wedgeRank,lanternRank,cartLoads,orders,leftAims,rightAims,leftPicks,rightPicks,leftVeins,rightVeins,veinCells,well0,well1,veinCents,veinPayouts,paidVeinCells,preHeartCents,fieldSales");
            bool orders = Array.IndexOf(args,"--no-orders") < 0;
            double sellingSeconds=0;
            int salesTrips=0, previousPassages=0, previousOpenings=0, passageTrips=0;
            using var route = new StreamWriter(File.Open(Path.Combine(output,"passages.csv"),FileMode.CreateNew,FileAccess.Write,FileShare.Read)) { AutoFlush=true };
            route.WriteLine("stage,shift,passages,openings,returnSec");
            bool explore = Array.IndexOf(args, "--shaft") < 0;
            bool novice = Array.IndexOf(args,"--novice") >= 0;
            bool compare = Array.IndexOf(args,"--marginal") >= 0;
            bool promotions = Array.IndexOf(args,"--promotions") >= 0;
            if (promotions && (!novice || compare))
                throw new ArgumentException("Use --promotions with --novice only");
            if ((compare && !novice) || (novice && (!orders || !explore)))
                throw new ArgumentException("Use --novice alone or with --marginal");
            w = new GameWorld(defs,seed);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            if (last != w.FinalStageNumber) throw new InvalidOperationException("Run all stages ending at the oil field");
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
            w.DynamiteBlast += (x,y,radius) => blasts++;
            w.AutoMiningPaid += (x,y,receipt) => { RecordIncome(receipt); auto += receipt.TotalCents; };
            w.RelicBonusPaid += bonus =>
            {
                if (heart != 0 || bonus <= 0 || bonus != preHeart)
                    throw new InvalidOperationException("Unexpected or repeated Heart credit");
                heart = bonus;
            };
            w.VeinPaid += VeinPaid;
            w.Sold += Sold;
            shop = new ShopPilot(w);
            using var marginal = compare ? new MarginalProbe(output,seed) : null;
            using var learner = novice ? new NovicePilot(w,seed,output,marginal) : null;
            if (promotions) learner.UseDepot = true;
            int Purchases() => learner?.Purchases ?? shop.Purchases;
            int Hires() => learner?.Hires ?? shop.Hires;
            var cpu = Stopwatch.StartNew();
            int prev = 0, shift = 0, total = 0, dry = 0, losses = 0;
            double allSeconds = 0, stageSeconds = 0;
            var stages = new List<object>();
            int leftAims=0, rightAims=0, leftPicks=0, rightPicks=0, rallies=0;
            int priorLeft=0, priorRight=0, priorCells=0;
            int stageLeftAims=0, stageRightAims=0, stageLeftPicks=0, stageRightPicks=0;
            double firstAimSeconds=-1, firstPickSeconds=-1, firstVeinSeconds=-1;
            BigInteger allHeart = 0, allCrew = 0, allAuto = 0, allPlayer = 0, allVein = 0, stageVein = 0;
            long allVeinCells=0, stageVeinCells=0;
            int allFieldSales=0, allPayouts=0, stagePayouts=0;
            double firstPayoutSeconds=-1;
            long totalHires = 0;
            int paidEntries = 0;
            while (true)
            {
                int n = w.StageNumber;
                if (prev != n) { shift = dry = losses = 0; stageSeconds = 0; prev = n; }
                total++;
                shift++;
                int speed = learner?.UsedSpeed ?? w.UnlockedSpeed;
                int size = w.Crew.Count;
                int wedgeRank=w.WedgeRank, lanternRank=w.LanternRank;
                long cost = n == last ? 0L : w.StageUnlockCost(n+1);
                double goal = w.StageGoalDepth;
                double startDepth = w.StageDeepMeters;
                var balance = w.Wallet.BalanceCents;
                var upkeepAtStart = w.Wallet.SpentBy[(int)SpendKind.Upkeep];
                bool hadHeart = w.HasRelic(RelicCatalog.Heart);
                player = auto = crew = vein = heart = preHeart = 0;
                sales = fieldSales = crewSales = blasts = veinPayouts = 0;
                paidVeinCells = 0;
                int haulsAtStart = w.ColonyHauls;
                var pilot = new FieldTrip(w, losses, explore, orders, learner, speed);
                w.Struck += pilot.ObserveStrike;
                long initialPicks = w.Player.LifetimeStrikes;
                if (startDepth >= goal || cost > 0)
                    throw new InvalidOperationException("An opened post still needs another shift or fee");
                int frames = 0, clearAt = -1, lastActivity = 0;
                int closingFrames=0;
                long mined = w.Terrain.TotalCellsRemoved;
                int soldCount = 0;
                string reason = "spent";
                while (w.StagePhase == StagePhase.Running)
                {
                    if (w.ReturningToPost && ++closingFrames>180*Hz)
                        throw new InvalidOperationException($"Return stalled S{n}/{shift} {w.LoadedBags} bags, player {w.Player.Motor.X:F2} {w.Player.Motor.Y:F2}, load {w.Player.Backpack.Fill01}.");
                    if (novice || frames % (8 * speed) == 0)
                    {
                        pilot.Step();
                        if (firstAimSeconds < 0 && pilot.LeftAims + pilot.RightAims > 0)
                            firstAimSeconds = allSeconds + frames / (double)Hz / speed;
                    }
                    w.Tick(1f / Hz);
                    frames++;
                    if (firstPickSeconds < 0 && pilot.LeftPicks + pilot.RightPicks > 0)
                        firstPickSeconds = allSeconds + frames / (double)Hz / speed;
                    if (firstVeinSeconds < 0 && w.LeftVeinFinds + w.RightVeinFinds > 0)
                        firstVeinSeconds = allSeconds + frames / (double)Hz / speed;
                    if (firstPayoutSeconds < 0 && veinPayouts > 0)
                        firstPayoutSeconds = allSeconds + frames / (double)Hz / speed;
                    if (w.StagePhase != StagePhase.Running) break;
                    if (frames % 12 != 0 || w.ReturningToPost) continue;
                    if (w.Terrain.TotalCellsRemoved != mined || sales + crewSales != soldCount)
                    {
                        mined = w.Terrain.TotalCellsRemoved;
                        soldCount = sales + crewSales;
                        lastActivity = frames;
                    }
                    if (w.StageCleared)
                    {
                        if (clearAt < 0) clearAt = frames;
                        // Let the last swing finish. Ending the shift settles partial bags.
                        if (novice ? frames-clearAt >= 3*speed*Hz : (frames - clearAt >= 3 * Hz && !pilot.PursuingRelic && !w.Player.IsSwinging)
                            || frames - clearAt > 90 * Hz)
                        { reason = "cleared"; w.RequestStageEnd(); }
                    }
                    // Returning to a deep work face at the start of a shift can easily
                    // take longer than 12 seconds. Give the party a full minute to arrive.
                    // The legacy reference bench cuts every shift at 1200 seconds.
                    // A productive learner stays out. Abort an actual runaway trial
                    // instead of purchasing extra upgrades by forcing a time limit.
                    if (novice && frames >= 7200 * Hz)
                        throw new InvalidOperationException("Two simulated hours without returning");
                    if (!w.ReturningToPost && ((!novice && lastActivity > 0 && frames - lastActivity > 12 * Hz && w.Player.PendingCount == 0)
                        || frames - lastActivity > 60 * Hz || (!novice && frames >= 1200 * Hz)))
                    {
                        var p = w.Player;
                        Console.WriteLine($"Idle S{n} shift {shift}: depth {w.StageDeepMeters:F1}, player {p.Motor.X:F1}/{p.Motor.Y:F1} {p.Motor.Mode}, stamina {p.Stamina:F2}, load {p.Backpack.Fill01:F2}, pending {p.PendingCount}, fail {p.LastFailKey}");
                        reason = "idle"; w.RequestStageEnd();
                    }
                }
                if(pilot.ExitReason != null && reason=="spent") reason=pilot.ExitReason;
                w.Struck -= pilot.ObserveStrike;
                rallies += pilot.Rallies;
                stageLeftAims += pilot.LeftAims;
                stageRightAims += pilot.RightAims;
                stageLeftPicks += pilot.LeftPicks;
                stageRightPicks += pilot.RightPicks;
                var upkeep = w.Wallet.SpentBy[(int)SpendKind.Upkeep] - upkeepAtStart;
                sellingSeconds+=closingFrames/(double)Hz/speed;
                if (closingFrames>1) salesTrips++;
                if (w.PassageCount>previousPassages) passageTrips++;
                route.WriteLine(FormattableString.Invariant($"{n},{shift},{w.PassageCount-previousPassages},{w.PassageOpenings-previousOpenings},{closingFrames/(double)Hz/speed:F3}"));
                previousOpenings=w.PassageOpenings;
                previousPassages=w.PassageCount;
                if (w.LastStageEnd == StageEnd.Collapsed)
                {
                    reason = "collapsed";
                    losses++;
                    Console.WriteLine($"Collapse S{n} shift {shift} after {frames / 60.0:F1}s at {w.Player.Motor.X:F1}/{w.Player.Motor.Y:F1}, hits {w.Player.LifetimeStrikes - initialPicks}, max {w.StageDeepMeters:F2}m");
                }
                bool hasHeart = w.HasRelic(RelicCatalog.Heart);
                if (heart != (!hadHeart && hasHeart ? preHeart : BigInteger.Zero))
                    throw new InvalidOperationException("Heart credit differs from the pre-discovery sales ledger");
                foreach (var site in w.Relics)
                    if (site.Revealed != site.Owned)
                        throw new InvalidOperationException("Discovery did not grant relic " + site.Id);
                BigInteger earned = player + vein + auto + crew + heart;
                if (w.Wallet.BalanceCents != balance + earned - upkeep)
                    throw new Exception($"Sale mismatch: {w.Wallet.BalanceCents - balance} vs {earned}, upkeep {upkeep}");
                if (w.ColonyHauls-haulsAtStart != sales+crewSales || veinPayouts > w.Player.LifetimeStrikes-initialPicks)
                    throw new InvalidOperationException("Shipments or vein payments counted twice");
                allHeart += heart; allFieldSales += fieldSales;
                allCrew += crew; allAuto += auto; allPlayer+=player;
                stageVein += vein; stagePayouts += veinPayouts; stageVeinCells += paidVeinCells;
                double play = frames / (double)Hz / speed;
                stageSeconds += play; allSeconds += play;
                int buys = Purchases(), hires = Hires();
                BigInteger beforeShop = w.Wallet.BalanceCents;
                if (novice) learner.CheckOffice(total, w.FinalStage && w.StageCleared);
                if (!novice && (!w.FinalStage || !w.StageCleared)) shop.BuySpeed();
                bool done = w.StageCleared && (n == last || w.NextStageUnlocked);
                if (done && cost > 0) paidEntries++;
                if (done) beforeShop -= cost;
                if (done && n == last)
                {
                    w.SelectWell(w.FirstOilLitres(1) > w.FirstOilLitres(0) ? 1 : 0);
                    if (!w.OilFieldReached || w.GoalReached || !w.InstallOilPipe() || !w.OilPipeInstalled || !w.GoalReached)
                        throw new InvalidOperationException("The oil field did not reach its installation ending");
                    reason = "installed";
                }
                if (novice) learner.Shop(done && n == last);
                else if (!done || n < last) shop.Shop();
                totalHires += Hires()-hires;
                if (w.Wallet.BalanceCents < 0 || w.Wallet.BalanceCents > beforeShop) throw new Exception("Invalid shop balance");
                file.WriteLine(string.Join(",", n, goal, shift, w.StageDeepMeters, frames/(double)Hz, speed, play, size, blasts,
                    player,auto,crew,sales,crewSales,done ? cost : 0L,Purchases()-buys,Hires()-hires,beforeShop-w.Wallet.BalanceCents,
                    w.Wallet.BalanceCents,learner?.UsedSpeed ?? w.UnlockedSpeed,w.Crew.Count,L("player.range"),L("player.backpack"),L("crew.range"),L("crew.backpack"),
                    L("player.dynamiteRadius"),L("player.dynamiteInterval"),reason,cpu.Elapsed.TotalSeconds,upkeep,
                    w.RelicCount,done && n < last ? n + 1 : 0,heart,hasHeart ? 1 : 0,startDepth,
                    w.Player.LifetimeStrikes-initialPicks,w.Exploration.Finds,w.Exploration.Chains,w.Exploration.Collapses,
                    w.Exploration.BonusCells,w.Exploration.OilSamples,w.ColonyTileCount,w.ColonyRoadCount,w.ColonyStationCount,
                    w.ColonyHauls,w.ColonyMeters,w.CrewCarrierCount,w.CrewRelayCount,pilot.Rallies,w.CrewHatches,
                    clearAt < 0 ? -1d : clearAt/(double)Hz/speed,w.Exploration.Well,w.OilPipeInstalled ? w.FirstOilLitres(w.Exploration.Well) : 0,wedgeRank,lanternRank,w.CartLoads,
                    orders?1:0,pilot.LeftAims,pilot.RightAims,pilot.LeftPicks,pilot.RightPicks,
                    w.LeftVeinFinds,w.RightVeinFinds,w.SideVeinCells,w.FirstOilLitres(0),w.FirstOilLitres(1),
                    vein,veinPayouts,paidVeinCells,preHeart,fieldSales));
                if (done)
                {
                    stages.Add(new
                    {
                        stage=n, depth=goal, seconds=stageSeconds,
                        veinCents=stageVein.ToString(), veinPayouts=stagePayouts, paidVeinCells=stageVeinCells,
                        leftAims=stageLeftAims, rightAims=stageRightAims, leftPicks=stageLeftPicks, rightPicks=stageRightPicks,
                        leftVeins=w.LeftVeinFinds-priorLeft, rightVeins=w.RightVeinFinds-priorRight, veinCells=w.SideVeinCells-priorCells
                    });
                    leftAims+=stageLeftAims; rightAims+=stageRightAims;
                    leftPicks+=stageLeftPicks; rightPicks+=stageRightPicks;
                    allVein+=stageVein; allPayouts+=stagePayouts; allVeinCells+=stageVeinCells;
                    stageVein=0; stagePayouts=0; stageVeinCells=0;
                    stageLeftAims=stageRightAims=stageLeftPicks=stageRightPicks=0;
                    priorLeft=w.LeftVeinFinds; priorRight=w.RightVeinFinds; priorCells=w.SideVeinCells;
                }
                if (done || shift % 10 == 0)
                    Console.WriteLine($"S{n} shift {shift} depth {w.StageDeepMeters:F1} x{speed} crew {size}, exploratory picks {leftPicks+stageLeftPicks}/{rightPicks+stageRightPicks}, veins {w.LeftVeinFinds}/{w.RightVeinFinds}, {stageSeconds:F1}s, total {allSeconds:F1}s, runtime {cpu.Elapsed.TotalSeconds:F1}s");
                Console.Out.Flush();
                if (done && n == last) break;
                dry = w.StageDeepMeters <= startDepth && sales + crewSales + veinPayouts == 0 ? dry + 1 : 0;
                if (dry >= 6 || shift >= 100) throw new Exception($"No route or budget to clear stage {n}");
                w.StartStage();
                if (w.StageNumber != n + (done ? 1 : 0)) throw new Exception("Stage transition mismatch");
            }
            if (allCrew <= 0 || allAuto <= 0 || totalHires == 0 || w.UnlockedSpeed <= 1)
                throw new Exception("Incomplete team simulation");
            if (!orders && rallies != 0) throw new InvalidOperationException("Unexpected crew order");
            if (!explore && leftAims + rightAims > 0) throw new InvalidOperationException("Unexpected exploration input");
            File.WriteAllText(Path.Combine(output,"colony.json"),JsonSerializer.Serialize(w.CaptureColony(),
                new JsonSerializerOptions { IncludeFields = true }));
            File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new {
                novice,promotions,productiveTimeout=novice ? 0 : 1200,lessons=learner?.Lessons,trained=learner?.Unique,clicks=learner?.Clicks,misses=learner?.Misses,
                looks=learner?.Looks,wanderings=learner?.Wanderings,menuSeconds=learner?.MenuSeconds,commuteSeconds=learner?.TravelSeconds,
                visits=learner?.Visits,selectedSpeed=learner?.UsedSpeed,
                playerBurns=w.Magma.PlayerLosses,workerBurns=w.Magma.WorkerLosses,cooled=w.Magma.CellsCrusted,
                status="passed",total=last,passed=last,failed=0,seed,shifts=total,activeSeconds=allSeconds,installed=w.OilPipeInstalled,stages,
                orders,rallies,leftAims,rightAims,leftPicks,rightPicks,leftVeins=w.LeftVeinFinds,rightVeins=w.RightVeinFinds,veinCells=w.SideVeinCells,
                firstAimSeconds,firstPickSeconds,firstVeinSeconds,
                veinCents=allVein.ToString(), manualCents=(allPlayer+allVein).ToString(), firstPayoutSeconds,
                veinPayouts=allPayouts, paidVeinCells=allVeinCells,
                sellingSeconds,salesTrips,passages=w.PassageCount,openings=w.PassageOpenings,passageTrips,firstOilRecorded=w.HasOilRecord,
                well=w.Exploration.Well,well0=w.FirstOilLitres(0),well1=w.FirstOilLitres(1),litres=w.FirstOilLitres(w.Exploration.Well),playerCents=allPlayer.ToString(),workerCount=w.Crew.Count,
                explore,stations=w.ColonyStationCount,tiles=w.ColonyTileCount,hauls=w.ColonyHauls,roads=w.ColonyRoadCount,
                finds=w.Exploration.Finds,chains=w.Exploration.Chains,samples=w.Exploration.OilSamples,relays=w.CrewRelayCount,
                feeStages=paidEntries,relics=w.RelicCount,collect=true,heartCents=allHeart.ToString(),fieldSales=allFieldSales,
                teamCents=allCrew.ToString(),autoCents=allAuto.ToString(),hires=totalHires,speed=w.UnlockedSpeed
            }));
            return 0;
        }
    }
}
