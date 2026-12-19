using System;
using System.IO;
using System.Globalization;

namespace DeepMine
{
    // Passive measurements only. Never consume gameplay RNG, issue commands,
    // inspect ungenerated terrain, run another path query or advance the clock.
    internal sealed class HaulObserver : IDisposable
    {
        private readonly GameWorld w;
        private readonly StreamWriter trips, heat, relay;
        private int crossed, received, relayStage;
        private bool moving;
        private int next = 1, lastCount, lastInstalled;
        private double sent, lastPick;
        public HaulObserver(GameWorld world, string folder)
        {
            w=world;
            relay=new StreamWriter(Path.Combine(folder,"relay.csv")) { AutoFlush=true };
            relay.WriteLine("gameSeconds,playSeconds,event,depth,from,to,gateDepth,x,y,progress,distance,loads,bonus,workerPicks,assistedHits,manual");
            trips=new StreamWriter(Path.Combine(folder, "haul.csv")) { AutoFlush=true };
            heat=new StreamWriter(Path.Combine(folder, "contact.csv")) { AutoFlush=true };
            trips.WriteLine("gameSeconds,playSeconds,depth,carriers,cartCarriers,deliveries,metres,travelSeconds,savedSeconds,cartMetres,cartSaved,splices,shorterMetres,cartSales,workerPicks,crew,worker,loadedDepth,cart,deepestAtContact,workBonus,assistedHits");
            heat.WriteLine("gameSeconds,depth,playerX,playerY,picksSinceJoin,lastSuccessBeforeLoss,activeHeat");
            w.StageStarted+=Enter;
            w.StageEnded+=Leave;
            w.Struck+=Hit;
        }

        private void Enter() { sent=w.Player.LifetimeStrikes; lastPick=-1; }
        private void Hit(Agent a, MiningShape s, StrikeResult r)
        {
            if(a.IsPlayer && r.Removed>0) lastPick=w.Clock.SimTime;
            if(a is WorkerAgent miner && r.Removed>0 && w.IsExpressDigging(miner)) ++assistedHits;
        }
        private void Leave(StageEnd reason)
        {
            if (reason!=StageEnd.Collapsed) return;
            heat.WriteLine(FormattableString.Invariant($"{w.Clock.SimTime:F3},{w.StageDeepMeters:F2},{w.Player.Motor.X:F2},{w.Player.Motor.Y:F2},{w.Player.LifetimeStrikes-sent},{lastPick:F2},{w.Magma.ActiveCount}"));
        }

        public void Sample(double seconds,double real,int hits)
        {
            bool active=w.RelayActive;
            bool change=w.StageNumber!=relayStage;
            string evt=change?"post":w.RelayLoads>received?"arrive":
                w.RelayCrossings>crossed?"cross":active!=moving ? (active?"depart":"stop") : null;
            if(evt!=null)
            {
                relay.WriteLine(FormattableString.Invariant($"{seconds:F3},{real:F3},{evt},{w.StageDeepMeters:F2},{w.RelayFromDepth},{w.StageBaseDepth},{w.RelayLastGateDepth:F2},{w.RelayX:F2},{w.RelayY:F2},{w.RelayProgress:F4},{w.RelayLastDistance:F1},{w.RelayLoads},{w.ExpressDigPercent},{hits},{assistedHits},{w.Player.LifetimeStrikes}"));
                moving=active;
                crossed=w.RelayCrossings;
                received=w.RelayLoads;
                relayStage=w.StageNumber;
            }
            int pass=w.ExpressTrips;
            bool used=pass>lastCount;
            if (!used && w.StageNumber==next && w.ExpressDeliveries==lastInstalled &&
                seconds<nextTime && !w.OilFieldReached) return;
            if(seconds>=nextTime)nextTime+=20;
            next=w.StageNumber;
            lastCount=pass;
            lastInstalled=w.ExpressDeliveries;
            int id=used?w.ExpressWorkerId:0;
            bool cart=used && w.Crew.Get(id)?.IsCartDriver==true;
            trips.WriteLine(FormattableString.Invariant($"{seconds:F3},{real:F3},{w.StageDeepMeters:F2},{pass},{w.ExpressCartTrips},{w.ExpressDeliveries},{w.ExpressMeters:F3},{w.ExpressTravelSeconds:F3},{w.ExpressSecondsSaved:F3},{w.ExpressCartMeters:F3},{w.ExpressCartSecondsSaved:F3},{w.Crew.ShortcutSplices},{w.Crew.ShortcutMeters:F3},{w.CartTrips},{hits},{w.Crew.Count},{id},{(used?-w.ExpressY:0):F2},{cart},{(used?w.StageDeepMeters:0):F2},{w.ExpressDigPercent},{assistedHits}"));
        }

        private double nextTime;
        private long assistedHits;
        public void Dispose()
        {
            w.StageStarted-=Enter;
            w.StageEnded-=Leave;
            w.Struck-=Hit;
            trips.Dispose();
            heat.Dispose();
            relay.Dispose();
        }
    }
}
