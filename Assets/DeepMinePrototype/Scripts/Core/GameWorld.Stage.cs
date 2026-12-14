using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum StagePhase
    {
        /// <summary>The dig is on: the world ticks.</summary>
        Running = 0,
        /// <summary>Between digs, at the sale point: the world stands still.</summary>
        Hub = 1
    }

    public enum StageEnd
    {
        None = 0,
        /// <summary>Nobody has stamina or a load left.</summary>
        Exhausted = 1,
        /// <summary>The player closed the dig at the sale point.</summary>
        Returned = 2,
        /// <summary>The melt reached the player: what was carried is gone.</summary>
        Collapsed = 3
    }

    /// <summary>
    /// Stage rules (Balance.stage): a stage is one dig from its sale point. Stamina does not come back, a loaded backpack
    /// costs stamina every second on the move, and once the mine is as deep as the stage's goal the next dig starts from a
    /// new sale point down there, standing on a floor laid across what was dug.
    /// </summary>
    public sealed partial class GameWorld
    {
        private StageDef stage;
        public int StageNumber = 1;
        public StagePhase StagePhase;
        /// <summary>The goal depth of StageNumber has been dug: the next stage can be unlocked.</summary>
        public bool StageCleared;
        /// <summary>Highest stage paid for (1 = only the first). The next dig goes a stage down only into one paid for.</summary>
        public int StageUnlocked = 1;
        /// <summary>Pickaxe strength each stage's ground needs (index = stage), filled as far as asked.</summary>
        private readonly System.Collections.Generic.List<int> stagePower = new System.Collections.Generic.List<int>();
        public StageEnd LastStageEnd;
        /// <summary>Deepest cell mined in this world (cells, negative down) and the column it was in.</summary>
        public long StageDeepCellY;
        public long StageDeepCellX;
        /// <summary>Id of the sale point this stage starts from (0: the camp on the surface).</summary>
        public int StagePostId;
        public int StageRuns;
        public int PlayerDynamite;
        /// <summary>Money earned since the dig began (for the screen between digs).</summary>
        public System.Numerics.BigInteger StageEarnedCents;
        private System.Numerics.BigInteger stageEarnedAtStart;
        private float stageDoneFor;
        private bool stageEndAsked;
        public event Action StageStarted;
        public event Action<StageEnd> StageEnded;

        public bool StageRules
        {
            get { return stage != null; }
        }

        public StageDef Stage
        {
            get { return stage; }
        }

        /// <summary>Depth (m) the mine must reach to clear a stage (1-based); 0 for stage 0 (the surface).</summary>
        public double StageDepthOf(int number)
        {
            if (stage == null || number <= 0)
            { return 0.0; }
            float[] d = stage.depths;
            if (d == null || d.Length == 0)
            { return number * (double)stage.depthStepAfter; }
            if (number <= d.Length)
            { return d[number - 1]; }
            return d[d.Length - 1] + (number - d.Length) * (double)stage.depthStepAfter;
        }

        public double StageGoalDepth
        {
            get { return StageDepthOf(StageNumber); }
        }

        public double StageBaseDepth
        {
            get { return StageDepthOf(StageNumber - 1); }
        }

        public double StageDeepMeters
        {
            get { return -StageDeepCellY * WorldConstants.CellSize; }
        }

        /// <summary>How far the dig is toward this stage's goal, 0..1.</summary>
        public float StageProgress
        {
            get
            {
                // A mine from the shorter stage table may have a post between today's goals.
                Facility post = StagePostId != 0 ? Facilities.Get(StagePostId) : null;
                double a = post != null ? -post.y : StageBaseDepth;
                double b = StageGoalDepth;
                return b <= a ? 1f : (float)Math.Max(0.0, Math.Min(1.0, (StageDeepMeters - a) / (b - a)));
            }
        }

        public Facility StageSalePoint
        {
            get
            {
                Facility f = StagePostId != 0 ? Facilities.Get(StagePostId) : null;
                return f != null ? f : Facilities.HQ;
            }
        }

        /// <summary>
        /// Stage rules: the hiring skill comes with its first worker, free, at once: the plainest one a resume can be
        /// (level 1, the lowest stats). Between digs he waits out of sight with the rest of the crew; the next dig takes
        /// him down. Only for an empty crew, so a save that already has workers gets no extra one.
        /// </summary>
        private void GrantStarterWorker()
        {
            if (stage == null || Crew.Count > 0)
            { return; }
            RecruitmentData rd = Defs.Recruitment;
            Resume r = Recruitment.Generate(++Recruitment.Serial, 0, Clock.SimTime, 1);
            r.mineRate = rd.mineRateMin;
            r.moveKmh = rd.moveKmhMin;
            r.maxStamina = rd.staminaMin;
            r.level = Recruitment.LevelMin(1);
            Recruitment.HiredCount++;
            WorkerAgent a = Crew.Spawn(r, 0);
            PlaceAtHQ(a);
            a.LastSurfaceTime = Clock.SimTime;
            a.Backpack.Clear();
            Crew.StageCollapse(a);
            a.StageHidden = true;
            Dialogue.InjectEvent("new_hire", a);
        }

        /// <summary>
        /// Stage rules: how many workers may be hired after each dig (the crew-size skill: 1, then 2, 3 ...; none before
        /// hiring is unlocked). The crew itself has no cap here, only MaxWorkers.
        /// </summary>
        public int HiresPerRound
        {
            get { return stage == null ? int.MaxValue : (Upgrades.Level("crew.recruit") > 0 ? Math.Max(1, (int)UpgradeOr("crew.slots", 1f)) : 0); }
        }

        /// <summary>Hires made since the last dig ended (the free starter worker does not count). Saved: a reload gives no extra hires.</summary>
        public int HiresThisRound;

        public int HiresLeftThisRound
        {
            get { return stage == null ? int.MaxValue : Math.Max(0, HiresPerRound - HiresThisRound); }
        }

        /// <summary>What opening stage `number` costs (cents); 0 for the first.</summary>
        public long StageUnlockCost(int number)
        {
            if (stage == null || number <= 1)
            { return 0; }
            long[] table = stage.unlockCents;
            if (table == null || table.Length == 0)
            { return 0; }
            int i = number - 2;
            if (i < table.Length)
            { return table[i]; }
            if (stage.unlockGrowthAfter <= 1f)
            { return table[table.Length - 1]; }
            double c = table[table.Length - 1];
            double growth = stage.unlockGrowthAfter;
            for (int k = table.Length; k <= i && c < 4e18; k++)
            {
                c *= growth;
            }
            return c >= 4e18 ? 4000000000000000000L : (long)Math.Round(c);
        }

        /// <summary>The stage after this one is paid for: the next dig goes down into it.</summary>
        public bool NextStageUnlocked
        {
            get { return StageUnlocked > StageNumber; }
        }

        /// <summary>Between digs, this stage's depth dug and the next one not yet paid for.</summary>
        public bool CanUnlockNextStage
        {
            get { return stage != null && StagePhase == StagePhase.Hub && StageCleared && !NextStageUnlocked; }
        }

        /// <summary>Pays for the next stage (between digs, once this one is cleared). The next dig goes down into it.</summary>
        public bool UnlockNextStage()
        {
            if (!CanUnlockNextStage)
            { return false; }
            if (!Wallet.TrySpend(StageUnlockCost(StageNumber + 1), SpendKind.Upgrade))
            { return false; }
            StageUnlocked = StageNumber + 1;
            return true;
        }

        /// <summary>
        /// The pickaxe strength stage `number` needs: the hardest breakable ground any stage up to it reaches (its strata,
        /// deposits, magma shells and geodes, read from WorldGen; at least 2, at most 12).
        /// </summary>
        public int StagePower(int number)
        {
            number = Math.Max(1, number);
            while (stagePower.Count <= number)
            {
                int n = stagePower.Count;
                int before = n > 1 ? stagePower[n - 1] : 2;
                int[] table = stage != null ? stage.powers : null;
                int listed = n > 0 && table != null && table.Length > 0 ? table[Math.Min(n, table.Length) - 1] : 2;
                stagePower.Add(n == 0 ? 2 : Math.Max(Math.Max(before, listed), BandPower(StageDepthOf(n - 1), StageDepthOf(n))));
            }
            return stagePower[number];
        }

        private int BandPower(double a, double b)
        {
            WorldGenData g = Defs.WorldGen;
            int h = 2;
            if (g.strata != null)
            {
                double top = 0.0;
                for (int i = 0; i < g.strata.Length; i++)
                {
                    StratumDef s = g.strata[i];
                    if (top < b && s.maxDepth > a)
                    {
                        h = Math.Max(h, HardnessOf(s.material));
                    }
                    top = s.maxDepth;
                }
            }
            if (g.deposits != null)
            {
                for (int i = 0; i < g.deposits.Length; i++)
                {
                    DepositDef d = g.deposits[i];
                    if (d.minDepth < b && d.maxDepth > a)
                    {
                        h = Math.Max(h, HardnessOf(d.material));
                    }
                }
            }
            if (g.magma != null && g.magma.enabled && b > g.magma.minDepth)
            {
                h = Math.Max(h, HardnessOf(g.magma.shell));
            }
            if (g.caves != null && g.caves.enabled && g.caves.geodeChance > 0f && b > g.caves.geodeMinDepth && a < g.caves.geodeMaxDepth)
            {
                h = Math.Max(h, Math.Max(HardnessOf(g.caves.geodeShell), HardnessOf(g.caves.geodeCrystal)));
            }
            return Math.Min(12, h);
        }

        /// <summary>Hardness of a material by key; 0 for an unknown one and for what no pickaxe breaks (99: bridges, magma).</summary>
        private int HardnessOf(string key)
        {
            byte id;
            if (string.IsNullOrEmpty(key) || !Defs.Materials.TryIdOf(key, out id))
            { return 0; }
            MaterialDef m = Defs.Materials.Get(id);
            return m == null || m.Hardness >= 99 ? 0 : m.Hardness;
        }

        private float CarryDrain(Agent a)
        {
            return a.IsPlayer ? UpgradeOr("player.carry", stage.carryDrainPerSecond) : UpgradeOr("crew.carry", stage.carryDrainPerSecond);
        }

        private void InitStage(BalanceData b)
        {
            stage = b.stage != null && b.stage.enabled ? b.stage : null;
            Fmt.MassDivisor = stage != null ? Math.Max(1, stage.valueDivisor) : 1;
        }

        private void NewGameStage()
        {
            StageNumber = 1;
            StageUnlocked = 1;
            StagePhase = StagePhase.Running;
            StageCleared = false;
            LastStageEnd = StageEnd.None;
            StageDeepCellY = 0;
            StageDeepCellX = 0;
            StagePostId = 0;
            StageRuns = 0;
            HiresThisRound = 0;
            stageDoneFor = 0f;
            stageEndAsked = false;
            if (stage == null)
            { return; }
            BeginStageRun();
        }

        /// <summary>A loaded mine opens on the screen between digs, my miner at the stage's sale point.</summary>
        public void RestoreStage(int number, bool cleared, long deepX, long deepY, int postId)
        {
            if (stage == null)
            { return; }
            StageNumber = Math.Max(1, number);
            StageCleared = cleared;
            StageDeepCellX = deepX;
            StageDeepCellY = deepY;
            StagePostId = postId;
            Rights.FloorCellY = StageFloorCellY;
            StagePhase = StagePhase.Hub;
            LastStageEnd = StageEnd.None;
            StageEarnedCents = 0;
            Dynamites.Clear();
            // A mine saved before the upgrade station was taken away loses it here.
            for (int i = Facilities.All.Count - 1; i >= 0; i--)
            {
                if (Facilities.All[i].kind == FacilityKind.UpgradeTerminal)
                {
                    Facilities.Remove(Facilities.All[i]);
                }
            }
            int sx;
            int sy;
            StageStartNode(out sx, out sy);
            Player.Backpack.Clear();
            Player.StageOut = false;
            Player.Motor.Sinks = true;
            Player.Motor.Teleport(Nav, sx, sy);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                a.Backpack.Clear();
                Crew.StageCollapse(a);
                a.StageHidden = true;
            }
            if (Upgrades.Level("crew.recruit") > 0 && Recruitment.Pending.Count == 0)
            {
                Recruitment.FillStage(stage.resumeCount, Upgrades.Level("crew.talent"), Clock.SimTime);
            }
        }

        /// <summary>A strike landed (pick or dynamite): the deepest cell it took counts toward the goal.</summary>
        private void NoteStageStrike(MiningShape shape, StrikeResult r)
        {
            if (stage == null || r.Removed <= 0 || r.MinCellY >= StageDeepCellY)
            { return; }
            StageDeepCellY = r.MinCellY;
            StageDeepCellX = shape.CenterX;
            if (!StageCleared && StageDeepMeters >= StageGoalDepth)
            {
                StageCleared = true;
                RaiseToast("toast.stage_clear", null);
            }
        }

        /// <summary>From the screen between digs: the next dig begins (one stage down if the goal was dug and the next stage paid for).</summary>
        public void StartStage()
        {
            if (stage == null || StagePhase != StagePhase.Hub)
            { return; }
            if (StageCleared && NextStageUnlocked)
            {
                StageNumber++;
                StageCleared = false;
                BuildStagePost();
            }
            StagePhase = StagePhase.Running;
            BeginStageRun();
        }

        /// <summary>Stage rules: the pickaxe's power, above every ground's hardness and below the never-dug 99.</summary>
        public const int StagePickaxePower = 98;

        /// <summary>The row under the stage's goal depth: everything below it belongs to the next stage and is not dug.</summary>
        public long StageFloorCellY
        {
            get { return -(long)Math.Round(StageGoalDepth * WorldConstants.CellsPerMeter); }
        }

        private void BeginStageRun()
        {
            Rights.FloorCellY = StageFloorCellY;
            StageRuns++;
            stageDoneFor = 0f;
            stageEndAsked = false;
            LastStageEndIdleWorkers = 0;
            stageEarnedAtStart = Wallet.LifetimeEarnedCents;
            StageEarnedCents = 0;
            ApplyAllStats();
            PlayerAgent p = Player;
            p.CancelAll(this);
            p.Backpack.Clear();
            p.Stamina = p.MaxStamina;
            p.StageOut = false;
            PlayerDynamite = (int)UpgradeOr("player.dynamite", 0f);
            int sx;
            int sy;
            StageStartNode(out sx, out sy);
            p.Motor.Isolated = false;
            p.Motor.Sinks = true;
            p.Motor.Teleport(Nav, sx, sy);
            p.StageLastX = p.Motor.X;
            p.StageLastY = p.Motor.Y;
            int crewDynamite = (int)UpgradeOr("crew.dynamite", 0f);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                a.Backpack.Clear();
                a.Stamina = a.MaxStamina;
                a.StageOut = false;
                a.StageHidden = false;
                a.Dynamite = crewDynamite;
                a.Motor.Isolated = false;
                a.Motor.Teleport(Nav, sx, sy);
                a.StageLastX = a.Motor.X;
                a.StageLastY = a.Motor.Y;
                Crew.StageBegin(a);
            }
            Paths.ClearCache();
            if (StageStarted != null)
            {
                StageStarted();
            }
        }

        /// <summary>Where everyone stands when a dig begins: beside the stage's sale point.</summary>
        private void StageStartNode(out int rx, out int ry)
        {
            Facility f = StageSalePoint;
            double x = f != null ? f.x + (f.kind == FacilityKind.HQ ? 5.4 : 1.6) : 5.4;
            double y = f != null ? f.y : 0.0;
            int nx;
            int ny;
            Nav.NodeOfFoot(x, y, out nx, out ny);
            if (!Nav.FindNearestValid(nx, ny, 60, out rx, out ry))
            {
                rx = nx;
                ry = ny;
            }
        }

        /// <summary>
        /// The next stage's sale point: a room across the dug column at the depth of the goal just reached, with a floor
        /// laid under it (the pit below stays as it was dug).
        /// </summary>
        private void BuildStagePost()
        {
            double depth = StageBaseDepth;
            double cx = Math.Round(StageDeepCellX * WorldConstants.CellSize * 10.0) / 10.0;
            long half = (long)Math.Round(stage.platformWidthMeters * 0.5 * WorldConstants.CellsPerMeter);
            long centre = (long)Math.Round(cx * WorldConstants.CellsPerMeter);
            long floorY = -(long)Math.Round(depth * WorldConstants.CellsPerMeter);
            long top = floorY + (long)Math.Round(stage.platformHeightMeters * WorldConstants.CellsPerMeter) - 1;
            long thick = Math.Max(10L, (long)Math.Round(stage.platformFloorMeters * WorldConstants.CellsPerMeter));
            ExcavateAndTidy(centre - half, floorY, centre + half - 1, Math.Min(-1L, top));
            byte mat = Generator.MaterialAt(centre - half - 4, floorY - thick - 4);
            if (mat == WorldConstants.Air)
            {
                mat = Defs.Materials.IdOf("Stone");
            }
            Terrain.BeginBatch();
            try
            {
                for (long y = floorY - thick; y < floorY; y++)
                {
                    for (long x = centre - half; x < centre + half; x++)
                    {
                        Terrain.SetCell(x, y, mat);
                    }
                }
            }
            finally
            {
                Terrain.EndBatch();
            }
            Facility f = Facilities.Add(FacilityKind.Outpost, cx - 1.2, -depth, Defs.Balance.outpostWidthMeters * 0.5 - 0.2, 0, 0);
            f.lastSaleAt = Math.Max(1e-3, Clock.SimTime);
            Facilities.Add(FacilityKind.WorkLamp, cx + 1.0, -depth, 0.2, 0, 0);
            StagePostId = f.id;
            RestoreFoundations();
            Paths.ClearCache();
            // A new stage starts from its own sale point: the places where the stage above was dug are no front any more.
            Crew.ClearWorkFront();
        }

        /// <summary>The player closes the dig (at the sale point, or from the pause menu).</summary>
        public void RequestStageEnd()
        {
            if (stage != null && StagePhase == StagePhase.Running)
            {
                stageEndAsked = true;
            }
        }

        public bool PlayerAtStageSalePoint
        {
            get { return Facilities.SalePointAtFoot(Player.Motor.X, Player.Motor.Y) != null; }
        }

        /// <summary>The melt reached a character: it falls where it stands, what it carried is gone, nobody is lost for good.</summary>
        public void CollapseInStage(Agent a)
        {
            if (a.StageOut)
            { return; }
            a.StageOut = true;
            a.Backpack.Clear();
            a.Stamina = 0f;
            a.CancelSwingBeforeImpact();
            WorkerAgent wa = a as WorkerAgent;
            if (wa != null)
            {
                Crew.StageCollapse(wa);
                RaiseToast("toast.stage_down", wa.Name(Defs.Loc.IsKorean));
                return;
            }
            Player.CancelAll(this);
            EndStage(StageEnd.Collapsed);
        }

        private static bool StageSpent(Agent a)
        {
            return a.StageOut || (!a.HasStaminaForStrike && a.Backpack.IsEmpty);
        }

        /// <summary>
        /// A worker the dig no longer waits for: spent, or out of work for good (stamina left, nothing carried, no ground
        /// it can find or reach for stage.noWorkEndSeconds). One that walks, searches, waits for a route or carries
        /// anything is never done.
        /// </summary>
        private bool StageWorkerDone(WorkerAgent a)
        {
            if (StageSpent(a))
            { return true; }
            float wait = stage.noWorkEndSeconds > 0f ? stage.noWorkEndSeconds : 60f;
            return Crew.OutOfWork(a, wait);
        }

        /// <summary>Workers that had stamina left when the last dig closed by itself (they had no work): 0 when everyone was spent.</summary>
        public int LastStageEndIdleWorkers;

        private void TickStage(float dt)
        {
            if (stage == null || StagePhase != StagePhase.Running)
            { return; }
            Rights.FloorCellY = StageFloorCellY;
            StageEarnedCents = Wallet.LifetimeEarnedCents - stageEarnedAtStart;
            PlayerAgent p = Player;
            DrainCarrying(p, dt);
            if (!p.Backpack.IsEmpty && !p.IsSwinging)
            {
                Facility f = Facilities.SalePointAtFoot(p.Motor.X, p.Motor.Y);
                if (f != null)
                {
                    SellBackpack(p, f);
                }
            }
            // My miner decides for itself: while it has stamina or a load the dig stays open, whatever the crew does.
            bool all = StageSpent(p);
            int idle = 0;
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                DrainCarrying(a, dt);
                bool done = StageWorkerDone(a);
                all &= done;
                if (done && !StageSpent(a))
                {
                    idle++;
                }
            }
            if (stageEndAsked)
            {
                EndStage(StageEnd.Returned);
                return;
            }
            stageDoneFor = all ? stageDoneFor + dt : 0f;
            if (all && stageDoneFor >= stage.endDelaySeconds)
            {
                // Nobody done carries anything (spent means an empty backpack, out of work as well): closing loses no load.
                LastStageEndIdleWorkers = idle;
                EndStage(StageEnd.Exhausted);
            }
        }

        /// <summary>A loaded backpack costs stamina for every second on the move, the same every second.</summary>
        private void DrainCarrying(Agent a, float dt)
        {
            double x = a.Motor.X;
            double y = a.Motor.Y;
            bool moved = Math.Abs(x - a.StageLastX) > 1e-4 || Math.Abs(y - a.StageLastY) > 1e-4;
            a.StageLastX = x;
            a.StageLastY = y;
            if (!moved || a.StageOut || a.Backpack.IsEmpty || a.Stamina <= 0f)
            { return; }
            a.Stamina = Math.Max(0f, a.Stamina - CarryDrain(a) * dt);
        }

        private void EndStage(StageEnd why)
        {
            if (StagePhase != StagePhase.Running)
            { return; }
            StagePhase = StagePhase.Hub;
            LastStageEnd = why;
            // A stick still in the air does not wait for the next dig.
            Dynamites.Clear();
            StageEarnedCents = Wallet.LifetimeEarnedCents - stageEarnedAtStart;
            Player.CancelAll(this);
            // What nobody carried to the sale point is left in the pit.
            Player.Backpack.Clear();
            // Between digs my miner stands at the sale point, alone: the crew waits out of sight.
            int sx;
            int sy;
            StageStartNode(out sx, out sy);
            Player.StageOut = false;
            Player.Motor.Isolated = false;
            Player.Motor.Teleport(Nav, sx, sy);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                a.Backpack.Clear();
                Crew.StageCollapse(a);
                a.StageHidden = true;
            }
            // Every dig that ends opens a new round of hiring: a fresh pile of resumes and the full number of hires.
            HiresThisRound = 0;
            if (Upgrades.Level("crew.recruit") > 0)
            {
                Recruitment.FillStage(stage.resumeCount, Upgrades.Level("crew.talent"), Clock.SimTime);
            }
            if (StageEnded != null)
            {
                StageEnded(why);
            }
        }
    }
}
