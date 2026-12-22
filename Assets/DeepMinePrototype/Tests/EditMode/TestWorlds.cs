using System.IO;

namespace DeepMine.Tests
{
    /// <summary>Builds a GameWorld from the same JSON data files the game ships with.</summary>
    public static class TestWorlds
    {
        private static GameDefinitions cached;

        private static GameDefinitions cachedSpec;
        /// <summary>
        /// On inside a [SpecData] test: the balance tables are read from Fixtures/Spec, the data the progression spec's
        /// examples were written against. The game's own tables are tuned freely; the rules are tested on fixed ones.
        /// </summary>
        public static bool Spec;
        private static GameDefinitions cachedBare;
        private static GameDefinitions cachedSpecBare;
        /// <summary>
        /// On inside a [BareGround] test: the climbing frame does not stand in open space (Balance.frameEverywhere off), so
        /// the motor's own falls, jumps and edges are what is measured, as on the surface.
        /// </summary>
        public static bool Bare;
        private static GameDefinitions cachedStage;
        /// <summary>
        /// On inside a [StageRules] test: the game's own tables as shipped, stage rules on. Every other test runs the
        /// endless mine (Balance.stage off) on the upgrade table from before the stages (Fixtures/Classic).
        /// </summary>
        public static bool StageMode;
        /// <summary>On inside the jump fixtures: route jumps in the path graph (off in the game, Balance.aiJumpEdges).</summary>
        public static bool JumpEdges;
        private static readonly string[] SpecFiles = { "Data/Progression.json", "Data/WorldGen.json", "Data/Upgrades.json", "Art/MaterialCatalog.json" };

        public static string Read(string relative)
        {
            if (Spec)
            {
                for (int i = 0; i < SpecFiles.Length; i++)
                {
                    if (SpecFiles[i] == relative)
                    { return File.ReadAllText(Path.Combine("Assets/DeepMinePrototype/Tests/EditMode/Fixtures/Spec", Path.GetFileName(relative))); }
                }
            }
            if (!StageMode && relative == "Data/Upgrades.json")
            { return File.ReadAllText("Assets/DeepMinePrototype/Tests/EditMode/Fixtures/Classic/Upgrades.json"); }
            return File.ReadAllText(Path.Combine("Assets/DeepMinePrototype", relative));
        }

        public static GameDefinitions Defs()
        {
            if (StageMode)
            {
                if (cachedStage == null)
                {
                    cachedStage = Load();
                }
                return cachedStage;
            }
            if (Bare)
            {
                if (Spec)
                {
                    if (cachedSpecBare == null)
                    {
                        cachedSpecBare = Load();
                    }
                    return cachedSpecBare;
                }
                if (cachedBare == null)
                {
                    cachedBare = Load();
                }
                return cachedBare;
            }
            if (Spec)
            {
                if (cachedSpec == null)
                {
                    cachedSpec = Load();
                }
                return cachedSpec;
            }
            if (cached == null)
            {
                cached = Load();
            }
            return cached;
        }

        public static GameDefinitions Load()
        {
            GameDefinitions d = GameDefinitions.FromJson(Read("Data/Balance.json"), Read("Art/MaterialCatalog.json"), Read("Data/Tools.json"), Read("Data/Upgrades.json"), Read("Data/WorldGen.json"), Read("Data/Recruitment.json"), Read("Data/ResumeData.json"), Read("Data/Dialogue.json"), Read("Data/Localization.json"), Read("Data/Progression.json"));
            if (Bare)
            {
                d.Balance.frameEverywhere = false;
            }
            if (!StageMode)
            {
                d.Balance.stage = null;
            }
            if (JumpEdges)
            {
                d.Balance.aiJumpEdges = true;
            }
            return d;
        }

        // Tests of existing crews explicitly arrange the employee that used to
        // be granted by NewGame. New-game and draw tests never call this.
        public static WorkerAgent AddEmployee(GameWorld w)
        {
            var r = w.Recruitment.Generate(++w.Recruitment.Serial, 0, w.Clock.SimTime, 1);
            r.mineRate = w.Defs.Recruitment.mineRateMin;
            r.moveKmh = w.Defs.Recruitment.moveKmhMin;
            r.maxStamina = w.Defs.Recruitment.staminaMin;
            r.level = w.Recruitment.LevelMin(1);
            ++w.Recruitment.HiredCount;
            var a = w.Crew.Spawn(r, 0);
            PlaceAt(w, a, 5.4, 0);
            w.Crew.StageBegin(a);
            return a;
        }

        // Prepare market inventory at a real post. Routing has its own tests.
        public static SaleReceipt DepositAtPost(GameWorld w)
        {
            bool office = w.StagePhase == StagePhase.Hub;
            if (office) w.StartStage();
            var post = w.StageSalePoint;
            PlaceAt(w, w.Player, post.x, post.y);
            NUnit.Framework.Assert.IsTrue(w.PlayerAtStageSalePoint);
            var receipt = w.SellBackpack(w.Player, post);
            if (office)
            {
                w.RequestStageEnd();
                NUnit.Framework.Assert.IsTrue(RunUntil(w, () => w.StagePhase == StagePhase.Hub, 2));
            }
            return receipt;
        }

        public static GameWorld New(ulong seed = 12345)
        {
            GameWorld w = new GameWorld(Load(), seed);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            return w;
        }

        /// <summary>
        /// A world without natural caves, for tests that measure the planner on an engineered mine reaching far below the
        /// cave-free camp area (20 m): a cave under a lift stop or across a gallery would change the mine they measure.
        /// Cave paths themselves are covered by CaveTests.
        /// </summary>
        public static GameWorld NewWithoutCaves(ulong seed)
        {
            GameDefinitions d = Load();
            if (d.WorldGen.caves == null)
            {
                d.WorldGen.caves = new CaveGenDef();
            }
            d.WorldGen.caves.enabled = false;
            GameWorld w = new GameWorld(d, seed);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            return w;
        }

        public static void Run(GameWorld w, float seconds, float dt = 1f / 60f)
        {
            int steps = (int)System.Math.Ceiling(seconds / dt);
            for (int i = 0; i < steps; i++)
            {
                w.Tick(dt);
            }
        }

        public static bool RunUntil(GameWorld w, System.Func<bool> condition, float maxSeconds, float dt = 1f / 60f)
        {
            int steps = (int)System.Math.Ceiling(maxSeconds / dt);
            for (int i = 0; i < steps; i++)
            {
                if (condition())
                { return true; }
                w.Tick(dt);
            }
            return condition();
        }

        public static void PlaceAt(GameWorld w, Agent a, double footX, double footY)
        {
            int nx;
            int ny;
            w.Nav.NodeOfFoot(footX, footY, out nx, out ny);
            int rx;
            int ry;
            if (!w.Nav.FindNearestValid(nx, ny, 20, out rx, out ry))
            {
                rx = nx;
                ry = ny;
            }
            a.Motor.PlaceAt(w.Nav, rx, ry);
        }

        public static long SolidCount(GameWorld w, long x0, long y0, long x1, long y1)
        {
            long n = 0;
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    if (w.Terrain.IsSolid(x, y))
                    {
                        n++;
                    }
                }
            }
            return n;
        }
    }
}
