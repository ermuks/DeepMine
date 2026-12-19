using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using System.Linq;

namespace DeepMine
{
    // Matched starts, office cadence and purchase policy. Neither side gets
    // grants, terrain edits, private teleportation or assistance on a stall.
    internal static class ContinuousPilot
    {
        const int Hz = 60;
        public static int Measure(GameDefinitions defs, ulong seed, string output, bool join)
        {
            Directory.CreateDirectory(output);
            var w = new GameWorld(defs, seed, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            using var haulLog = new HaulObserver(w,output);
            using var shop = new NovicePilot(w,seed,output,null) { UseDepot=true };
            var actionDir = Path.Combine(output,"field");
            Directory.CreateDirectory(actionDir);
            // Shop randomness must not depend on the number of mouse inputs.
            using var visitor = new NovicePilot(w,seed,actionDir,null);
            using var file = new StreamWriter(Path.Combine(output,"depth.csv")) {AutoFlush=true};
            file.WriteLine("band,depth,gameSeconds,playSeconds,miners,picks,workerPicks,cartDeliveries,opened,used,cartUsed,auto,downs,incomeCents");
            using var links = new StreamWriter(Path.Combine(output,"links.csv")) {AutoFlush=true};
            links.WriteLine("gameSeconds,worker,x,y,cart");
            int visits=0, turns=0, downs=0, workersDown=0, crewHits=0, cartUsed=0, lastUse=0;
            int early=0, extras=0;
            double seconds=0, real=0, lastProgress=0, slowest=0;
            int speed=1, nextBand=1, nextVisit=60, leaveAt=4;
            long low=0;
            var results=new List<object>();
            var player=w.Player;
            int observation=0;
            using var progress = new StreamWriter(Path.Combine(output,"observations.csv")) { AutoFlush=true };
            progress.WriteLine("gameSeconds,playSeconds,depth,x,heroDepth,practice,lowestCrew,working,picks,crewPicks,cartTrips,activeMagma,playerLost,workerDown");
            FieldTrip pilot=null;
            w.Struck+=(a,s,r)=>{ if(!a.IsPlayer && r.Removed>0) crewHits++; else if (a.IsPlayer) pilot?.ObserveStrike(a,s,r); };
            w.StageEnded+=end=>{ if(end==StageEnd.Collapsed) downs++; };
            w.Toast+=(k,n)=>{if(k=="toast.stage_down")workersDown++;};
            void Buy()
            {
                shop.CheckOffice(++visits,false);
                shop.Shop(false);
                if(w.CanBuySign) w.BuySign();
                // Prioritise the first cart on both sides, subject to normal
                // tutorial, money, material and team requirements.
                if(w.Crew.Count>=3 && !w.Crew.HasCarts)
                    foreach(var a in w.Crew.Workers)
                        if(a.EquippedGear==StaffGear.None && w.CanMakeGear(a,StaffGear.Cart) && w.MakeGear(a,StaffGear.Cart)) break;
                speed=Math.Min(w.UnlockedSpeed,10);
                // Neither roster size nor depth changes the buying schedule.
                nextVisit += nextVisit < 600 ? 90 : 180;
                leaveAt=(int)seconds+8;
                Console.WriteLine($"OFFICE {visits} {seconds:F0}s {w.StageDeepMeters:F2}m crew={w.Crew.Count} cart={w.CartTrips} cash={w.Wallet.BalanceCents} speed={speed}");
            }
            while(!w.GoalReached && seconds<36000)
            {
                if(w.StagePhase==StagePhase.Hub)
                {
                    if(w.CanInstallOilPipe) { if (!w.InstallOilPipe()) throw new Exception("Install failed"); break; }
                    if(seconds>=nextVisit) Buy();
                    if(join && seconds>=leaveAt)
                    {
                        w.StartStage();
                        pilot=new FieldTrip(w,downs,true,true,visitor,speed);
                        turns++;
                    }
                }
                else if(seconds>=nextVisit || w.OilFieldReached)
                    w.RequestStageEnd();
                else if(join && !w.ReturningToPost) pilot.Step();
                w.Tick(1f/Hz);
                seconds+=1d/Hz; real+=1d/Hz/speed;
                haulLog.Sample(seconds,real,crewHits);
                if(seconds>=observation)
                {
                    observation+=20;
                    var active=w.Crew.Workers.Where(a=>!a.StageOut).ToList();
                    double deepest=active.Select(a=>-a.Motor.Y).DefaultIfEmpty(0).Max();
                    progress.WriteLine($"{seconds:F1},{real:F2},{w.StageDeepMeters:F2},{w.StageDeepCellX*.01:F2},{-player.Motor.Y:F2},{w.StagePhase},{deepest:F2},{active.Count(a=>a.IsSwinging)},{player.LifetimeStrikes},{crewHits},{w.CartTrips},{w.Magma.ActiveCount},{downs},{workersDown}");
                }
                if(w.PassageCount>lastUse)
                {
                    var visit=w.LatestPassage;
                    bool cart=w.Crew.Get(visit.WorkerId)?.IsCartDriver==true;
                    if(cart)cartUsed++;
                    links.WriteLine($"{seconds:F2},{visit.WorkerId},{visit.X:F2},{visit.Y:F2},{cart}");
                    lastUse=w.PassageCount;
                }
                if(w.StageDeepCellY<low)
                {
                    low=w.StageDeepCellY;
                    slowest=Math.Max(slowest,seconds-lastProgress);
                    lastProgress=seconds;
                }
                if(nextBand<w.StageNumber || nextBand==w.FinalStageNumber && w.OilFieldReached)
                {
                    double depth=w.StageDepthOf(nextBand);
                    file.WriteLine($"{nextBand},{depth},{seconds:F3},{real:F3},{w.Crew.Count},{player.LifetimeStrikes},{crewHits},{w.CartTrips},{w.PassageOpenings},{w.PassageCount},{cartUsed},{w.DynamiteBlasts},{downs},{w.Wallet.LifetimeEarnedCents}");
                    results.Add(new { depth,seconds,real,picks=player.LifetimeStrikes,crewHits,crew=w.Crew.Count,carts=w.CartTrips,used=w.PassageCount,cartUsed,downs });
                    Console.WriteLine($"DEPTH {depth} {seconds:F1}s play={real:F1}s crew={w.Crew.Count} visits={visits} used={w.PassageCount} cart={cartUsed}");
                    ++nextBand;
                }
                if(seconds-lastProgress>1200) { Console.WriteLine($"STALL {low}"); break; }
                if(w.StageNumber==1) early=w.Crew.Count;
                if(w.StageNumber>1 && w.StageNumber<4) extras=w.Crew.Count;
            }
            bool ok=w.OilPipeInstalled && results.Count==14 && crewHits>0 &&
                (join ? player.LifetimeStrikes>0 : player.LifetimeStrikes==0 && w.DynamiteBlasts==0);
            var report=new {status=ok?"passed":"failed",total=14,failed=ok?0:1,seed,join,installed=w.OilPipeInstalled,seconds,real,slowest,
                turns,visits,early,extras,hires=shop.Hires,upgrades=shop.Purchases,downs,workersDown,crewHits,crew=w.Crew.Count,
                picks=player.LifetimeStrikes,openings=w.PassageOpenings,used=w.PassageCount,cartUsed,carts=w.CartTrips,auto=w.DynamiteBlasts,
                moves=w.Magma.CellsMoved,income=w.Wallet.LifetimeEarnedCents.ToString(),depth=w.StageDeepMeters,stages=results};
            File.WriteAllText(Path.Combine(output,"result.json"), JsonSerializer.Serialize(report));
            return ok?0:2;
        }
    }
}
