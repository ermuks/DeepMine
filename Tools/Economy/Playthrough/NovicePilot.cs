using System;
using System.Collections.Generic;
using System.IO;

namespace DeepMine
{
    // A reproducible behavioural scenario, not telemetry. RNG for user choices
    // is isolated from the game's seed and never consumed by the comparison arms.
    internal sealed partial class NovicePilot : IDisposable
    {
        readonly GameWorld w;
        readonly Random rng;
        readonly StreamWriter log;
        readonly HashSet<int> trained = new();
        readonly MarginalProbe probe;
        public int Purchases, Hires, Lessons, UsedSpeed = 1, Clicks, Misses, Looks, Visits, Wanderings;
        public double MenuSeconds, TravelSeconds;
        public int Unique => trained.Count;
        public double Roll() => rng.NextDouble();
        public int Pick(int n) => rng.Next(n);
        public bool Chance(double p) => Roll() < p;
        static readonly string[] Office = { "economy.sell","crew.range","crew.backpack","crew.moveSpeed",
            "crew.power","crew.carry","crew.slots","crew.talent","crew.slots","crew.range","economy.sell" };
        int officeCursor;
        int shift, recent, loggedRelics;
        double menu, travel;
        int scenes, buttons;
        int turn;
        public NovicePilot(GameWorld world, ulong seed, string output, MarginalProbe probe)
        {
            w = world;
            this.probe = probe;
            rng = new Random(unchecked((int)seed * 31 + 105));
            log = new StreamWriter(File.Open(Path.Combine(output,"decisions.csv"),FileMode.CreateNew,FileAccess.Write,FileShare.Read)) { AutoFlush=true };
            log.WriteLine("shift,stage,action,detail,worker,levels,cents,staff,balance,seconds");
        }

        void Note(string action, string detail, int id=0, int ranks=0, long price=0, double seconds=0) =>
            log.WriteLine(string.Join(",",shift,w.StageNumber,action,detail,id,ranks,price,w.Crew.Count,w.Wallet.BalanceCents,seconds));
        void Bought(string what, string option, long price, int worker=0, int ranks=1)
        {
            Purchases += ranks;
            buttons++;
            Note(what,option,worker,ranks,price);
        }
        bool OfficeBuy(string id)
        {
            var d = w.Defs.GetUpgrade(id);
            if (d == null || d.retired || !w.Upgrades.ForSale(d)) return false;
            long price = w.Upgrades.NextCost(d);
            if (price < 0 || !w.Wallet.CanAfford(price) || !w.Upgrades.TryBuy(id)) return false;
            Bought("office",id,price);
            return true;
        }
        void Book(PlayerPage page, int count)
        {
            scenes++;
            for (int i=0;i<count;++i)
            {
                PlayerNode next = null;
                foreach(var slot in PlayerTraining.Nodes(page))
                {
                    if (!w.TrainingOpen(slot)) continue;
                    if (next != null && !Chance(.5)) break;
                    next = slot;
                }
                if (next==null) break;
                long quote = w.TrainingCost(next);
                if (!w.Wallet.CanAfford(quote) || !w.BuyTraining(next)) break;
                Bought("book",next.Skill.ToString(),quote);
            }
        }
        void Recruit()
        {
            if (w.WorkerRoom(null) <= 0 || w.Recruitment.Pending.Count == 0) return;
            scenes++;
            // Look only at the first few resumes. Often take the first one read.
            int count = Math.Min(w.Recruitment.Pending.Count, 1+Pick(3));
            var candidate = w.Recruitment.Pending[0];
            for (int i=1;i<count;++i)
            {
                var r = w.Recruitment.Pending[i];
                if (Chance(.5) && r.mineRate > candidate.mineRate) candidate=r;
            }
            long price = w.HireCostOf(candidate);
            if (!w.Wallet.CanAfford(price)) { Note("defer","hire",0,0,price); return; }
            probe?.Observe(w,shift,candidate);
            var a = w.Hire(candidate,null,price);
            if (a==null) throw new InvalidOperationException(w.LastHireRefusal.ToString());
            recent = w.Crew.Workers.IndexOf(a);
            Hires++;
            buttons++;
            Note("hire","board",a.Id,1,price);
        }
        void Teach()
        {
            if (w.Crew.Count==0) return;
            scenes++;
            var worker = w.Crew.Workers[Chance(.32) ? recent : Pick(w.Crew.Count)];
            var first = Chance(.33) ? StaffStat.Mining : (StaffStat)Pick(5);
            int limit = 1+Pick(3);
            for (int j=0;j<limit;++j)
            {
                var stat = (StaffStat)(((int)first+j)%5);
                long price = w.StaffPrice(worker,stat);
                if (price<=0 || !w.Wallet.CanAfford(price)) continue;
                int levels = 1;
                if (shift>10 && Chance(.22))
                {
                    long bulk = w.StaffBatchPrice(worker,stat,out int n);
                    if (n>1 && bulk < w.Wallet.BalanceCents/3)
                    { price=bulk; levels=n; }
                }
                bool ok = levels==1 ? w.TrainStaff(worker,stat,price) : w.TrainStaffBatch(worker,stat,levels,price);
                if (!ok) throw new InvalidOperationException("Staff quote changed");
                Lessons+=levels;
                trained.Add(worker.Id);
                Bought("staff",stat.ToString(),price,worker.Id,levels);
            }
        }
        public void CheckOffice(int visit, bool final)
        {
            shift=visit;
            scenes=buttons=0;
            // Record finds without charging an office visit, click or menu time.
            for(int i=0;i<RelicCatalog.Count;++i)
            {
                if (!w.HasRelic(i) || (loggedRelics & (1 << i)) != 0) continue;
                loggedRelics |= 1 << i;
                Note("relic",i.ToString());
            }
            if(!final) probe?.Observe(w,shift);
        }
        public void Shop(bool final)
        {
            if (w.StagePhase != StagePhase.Hub) throw new InvalidOperationException("Office is not open");
            if (!final)
            {
                // Follow the first-hire hint, buy a handful of visible items from one or two
                // pages, and visit a small sample of employees. No exhaustive cost search.
                if (UseDepot) VisitDepot();
                else if (w.Crew.Count==0)
                {
                    if (w.TrainingLevel(PlayerSkill.Stamina)==0 && shift>=2) Book(PlayerPage.Backpack,1);
                    if (w.TrainingLevel(PlayerSkill.Stamina)>0) { scenes++; OfficeBuy("crew.recruit"); }
                }
                bool earlyHire = Chance(.5);
                if (earlyHire && !UseDepot) Recruit();
                if (Chance(.45)) Teach();
                var page = (PlayerPage)(turn++ % 3);
                Book(page, 1+Pick(3)+(w.StageNumber>=5 ? 1 : 0));
                if (Chance(.52)) Book((PlayerPage)(((int)page+1+Pick(2))%3),1+Pick(3));
                if (Chance(.84))
                {
                    scenes++;
                    if (shift>=4 && Chance(.64)) OfficeBuy("economy.speed");
                    int count = 1+Pick(4);
                    for(int i=0;i<count;++i) OfficeBuy(Office[officeCursor++%Office.Length]);
                }
                if (UseDepot) ReviewCrew();
                else if (!earlyHire || (w.Crew.Count>4 && Chance(.18))) Recruit();
                if (Chance(.75)) Teach();
                if (w.Crew.Count>=4 && Chance(.37)) Teach();
                // Unlocking does not automatically choose a new speed. Some shifts stay
                // slow to follow a vein, others make use of the newest setting.
                int prev=UsedSpeed;
                if (UsedSpeed<w.UnlockedSpeed && Chance(.67)) UsedSpeed++;
                if (UsedSpeed>2 && Chance(.13)) UsedSpeed--;
                UsedSpeed=Math.Min(UsedSpeed, Math.Max(1,w.UnlockedSpeed));
                if (prev!=UsedSpeed) Note("speed",UsedSpeed.ToString());
                travel=shift <= 2 ? 9 : 3;
                TravelSeconds+=travel;
            }
            else travel=0;
            // Menu time is a separately reported sensitivity estimate, never added
            // to mining time or used to allow the crew to work behind the menu.
            menu = final ? 6 : 4 + 2.5*scenes + 1.5*buttons;
            MenuSeconds+=menu;
            Visits+=scenes;
            Note("menu",scenes.ToString(),0,buttons,0,menu);
            if (!final) Note("commute","office",0,0,0,travel);
        }
        public void Dispose() => log.Dispose();
    }

    // Keep the existing reference pilot intact. This adapter drives ordinary
    // ClickMine gestures for learners including invalid clicks and redirects.
    internal sealed class FieldTrip
    {
        readonly GameWorld w;
        readonly NovicePilot user;
        readonly DigPilot reference;
        readonly int speed;
        double next, lastMotion, lastX, lastY, spentAt=-1, returnAfter, hover;
        public string ExitReason { get; private set; }
        double lastCut;
        int retries;
        int dir, streak, left, right, leftHits, rightHits, rallies;
        PlayerCommand aim;
        int heading;
        public bool PursuingRelic => reference?.PursuingRelic ?? false;
        public int LeftAims => reference?.LeftAims ?? left;
        public int RightAims => reference?.RightAims ?? right;
        public int LeftPicks => reference?.LeftPicks ?? leftHits;
        public int RightPicks => reference?.RightPicks ?? rightHits;
        public int Rallies => reference?.Rallies ?? rallies;
        public FieldTrip(GameWorld world, int losses, bool explore, bool orders, NovicePilot visitor, int pace)
        {
            user=visitor; w=world; speed=pace;
            if (user==null) { reference = new DigPilot(world,losses,explore,orders); return; }
            lastMotion=lastCut=w.Clock.SimTime;
            next=w.Clock.SimTime + speed*(.8+2*user.Roll());
            returnAfter = speed*(7+user.Roll()*17);
            dir=user.Chance(.5) ? -1 : 1;
        }
        public void ObserveStrike(Agent agent, MiningShape shape, StrikeResult result)
        {
            if (reference!=null) { reference.ObserveStrike(agent,shape,result); return; }
            if (agent!=w.Player) return;
            if (result.Removed>0) { lastCut=w.Clock.SimTime; retries=0; }
            if (aim==null || w.Player.Current!=aim) return;
            aim=null;
            if (result.Removed>0 && heading!=0) { if (heading<0) ++leftHits; else ++rightHits; }
        }

        public void Step()
        {
            if (reference!=null) { reference.Step(); return; }
            var p=w.Player;
            double now=w.Clock.SimTime;
            if (w.ReturningToPost || w.StageCleared || now<next) return;
            next = now + speed*(.48+.8*user.Roll());
            if (user.Chance(.05)) { next+=speed*(1+3*user.Roll()); user.Looks++; }
            var m=p.Motor;
            if (p.StageOut || p.Stamina<=0)
            {
                if (spentAt<0) spentAt=now;
                if (now-spentAt>returnAfter) { ExitReason="rest"; w.RequestStageEnd(); return; }
            }
            if (p.IsSwinging || p.Job!=null || p.UnloadTimer>0) { lastMotion=now; return; }
            if (Math.Abs(m.X-lastX)+Math.Abs(m.Y-lastY)>.07)
            { lastMotion=now; lastX=m.X; lastY=m.Y; }
            if (p.PendingCount>0)
            {
                if (now-lastMotion<Math.Max(8,4*speed)) return;
                p.CancelAll(w); lastMotion=now;
            }
            if (!p.CanStartMining || !m.Settled || m.SinkPending(w.Nav)) return;
            // Three or four unsuccessful taps on air: pan and right-click a
            // patch of explored tunnel, or walk to one side of the platform.
            // No access to the deepest cell, a distance field or a future path.
            if (now-lastCut>4.5*speed && now-lastMotion>2*speed)
            {
                if (retries>=5) { ExitReason="regroup"; w.RequestStageEnd(); return; }
                ++retries; ++user.Wanderings;
                var eye=p.ReachOrigin(w);
                double x=m.X+(user.Roll()-.5)*1.8;
                double y=m.Y-2.5-user.Roll()*2;
                if (TerrainQuery.Raycast(w.Terrain,eye.x,eye.y,x,y,5.5,out var cx,out var cy,out _))
                {
                    x=(cx+.5)*WorldConstants.CellSize;
                    y=(cy+.5)*WorldConstants.CellSize+.12;
                }
                if (y>m.Y-.28 || retries%3==0) { x=m.X+(retries%2==0 ? 1 : -1)*(1.1+user.Roll()*1.6); y=m.Y; }
                p.IssueMove(w,x,y);
                lastMotion=now;
                return;
            }
            if (now>hover && w.Crew.Count>1 && user.Chance(.035))
            {
                if (w.SetCrewOrder(CrewOrder.Rally)) ++rallies;
                hover=now+40*speed;
            }
            double dx,dy;
            // Follow short runs along a wall, including walls without clues. Only
            // the eight-direction HUD signal can bias the direction of a detour.
            if (streak==0 && user.Chance(.21))
            {
                streak=1+user.Pick(4);
                dir=user.Chance(.68) ? -dir : dir;
                if(user.Chance(.45) && w.RelicBearing(out int sx,out _,out _) && sx!=0) dir=sx;
            }
            if(streak>0)
            {
                --streak;
                dx=dir*(.35+.95*user.Roll()); dy=.25-.62*user.Roll();
            }
            else
            {
                dx=(user.Roll()-.5)*.37;
                dy=-.20-.58*user.Roll();
            }
            user.Clicks++;
            var command=p.ClickMine(w,m.X+dx,m.Y+dy,speed);
            if(command==null) { user.Misses++; streak=0; return; }
            aim=command;
            heading=Math.Abs(dx)>=.3 ? Math.Sign(dx) : 0;
            if(heading<0) left++;
            if(heading>0) right++;
        }
    }
}
