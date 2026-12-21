using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class SideVeinPlayTests
    {
        private static IEnumerator Frame(string name)
        {
            // The income animation uses UI time, which can advance faster than wall time in a replay.
            float until = UiTime.Now + .32f;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (UiTime.Now < until && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.GreaterOrEqual(UiTime.Now, until, "UI clock stalled");
            var dir=GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir,name+".png"));
            yield return null;
        }

        private static bool HasDot(Mesh mesh,long cellX,long cellY)
        {
            const int step = WorldArtGrid.CellsPerDot;
            long left = (long)WorldArtGrid.DotIndex(cellX)*step;
            long bottom = (long)WorldArtGrid.DotIndex(cellY)*step;
            bool here = false;
            var vertices = mesh.vertices;
            for (int i=0;i<vertices.Length;i+=4)
            {
                Vector3 lo=vertices[i], hi=vertices[i+2];
                double x=lo.x*WorldConstants.CellsPerMeter+GameBootstrap.Origin.OriginCellX;
                double y=lo.y*WorldConstants.CellsPerMeter+GameBootstrap.Origin.OriginCellY;
                Assert.AreEqual(System.Math.Round(x/step)*step,x,.002,"absolute art grid X");
                Assert.AreEqual(System.Math.Round(y/step)*step,y,.002,"absolute art grid Y");
                Assert.AreEqual(WorldArtGrid.DotMeters,hi.x-lo.x,.00001f,"one player art dot wide");
                Assert.AreEqual(WorldArtGrid.DotMeters,hi.y-lo.y,.00001f,"one player art dot tall");
                if (System.Math.Abs(left-x)<.002 && System.Math.Abs(bottom-y)<.002) here=true;
            }
            return here;
        }

        // The two spring sites share the same survey mesh. Only the unclaimed
        // one should have a white exterior, even while the camera changes scale.
        [UnityTest]
        public IEnumerator TraceRimFollowsWorldScaleAndVanishesOnRecovery()
        {
            bool before=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w=host.World;
                if (w.StagePhase==StagePhase.Hub) w.StartStage();
                host.SetSpeed(.1f);
                w.Nav.NodeOfFoot(12,0,out int nx,out int ny);
                w.Player.Motor.Teleport(w.Nav,nx,ny);
                host.CameraCtl.LookAt(12,-.55);
                const int x=1163,y=-57;
                w.Terrain.BeginBatch();
                try
                {
                    for (int row=-95;row<=-20;row++)
                        for (int col=1080;col<=1320;col++)
                            w.Terrain.RemoveCell(col,row);
                }
                finally { w.Terrain.EndBatch(); }
                var save = new ExplorationSave();
                save.Patches.Add(new SurveyPatch { X=x, Y=y, Kind=FindKind.Spring, Trace=true });
                save.Patches.Add(new SurveyPatch { X=x+80, Y=y, Kind=FindKind.Spring });
                w.RestoreExploration(save);
                w.TickExploration(1);
                yield return Frame("rim-ready");
                var mesh=GameObject.Find("Survey sites").GetComponent<MeshFilter>().sharedMesh;
                var vertices=mesh.vertices;
                var colors=mesh.colors32;
                var anchor=GameBootstrap.Origin.CellToUnity(
                    WorldArtGrid.DotIndex(x)*WorldArtGrid.CellsPerDot,
                    WorldArtGrid.DotIndex(y)*WorldArtGrid.CellsPerDot,0);
                const float half=WorldArtGrid.DotMeters*.5f;
                var body=new System.Collections.Generic.HashSet<Vector2Int>();
                var border=new System.Collections.Generic.HashSet<Vector2Int>();
                for (int i=0;i<vertices.Length;i+=4)
                {
                    var lo=(vertices[i]-anchor)/half;
                    var hi=(vertices[i+2]-anchor)/half;
                    bool white=colors[i].Equals(new Color32(255,255,255,255));
                    if (!white && lo.x>10) continue; // Already used spring.
                    Assert.AreEqual(white ? 1 : 2,hi.y-lo.y,.002f);
                    Assert.AreEqual(Mathf.Round(lo.x),lo.x,.002f);
                    Assert.AreEqual(Mathf.Round(lo.y),lo.y,.002f);
                    for(int a=Mathf.RoundToInt(lo.x);a<Mathf.RoundToInt(hi.x);a++)
                    for(int b=Mathf.RoundToInt(lo.y);b<Mathf.RoundToInt(hi.y);b++)
                        Assert.IsTrue((white ? border : body).Add(new Vector2Int(a,b)));
                }
                Assert.IsNotEmpty(body);
                var expected=new System.Collections.Generic.HashSet<Vector2Int>();
                foreach(var dot in body)
                    for(int j=-1;j<=1;j++)
                    for(int i=-1;i<=1;i++)
                        expected.Add(dot+new Vector2Int(i,j));
                expected.ExceptWith(body);
                CollectionAssert.AreEquivalent(expected,border,"Outer half-dot ring only");

                int rim=System.Array.FindIndex(colors,c=>c.Equals(new Color32(255,255,255,255)));
                var ctl=host.CameraCtl;
                for(int z=0;z<ctl.ZoomPixelsPerCell.Length;z++)
                {
                    ctl.ZoomIndex=z;
                    for(int n=0;n<6;n++) yield return null;
                    var current=mesh.vertices;
                    float pixels=ctl.Cam.WorldToScreenPoint(current[rim+1]).y-
                                 ctl.Cam.WorldToScreenPoint(current[rim]).y;
                    Assert.AreEqual(ctl.PixelsPerCell*WorldArtGrid.CellsPerDot*.5f,pixels,.03f);
                    if (z==0) yield return Frame("rim-close");
                }
                ctl.ZoomIndex=3;
                var shape=MiningShape.Make(MiningShapeType.Blob,16,2,x,-101,0,-1);
                w.PlanExploreStrike(w.Player,shape);
                var hit=w.Mining.Strike(shape,w.Player.Gate,w.Player.Backpack,
                    new StrikeResult(w.Defs.Materials.Count),committed:true,directPickaxe:true);
                w.OnStrikeCompleted(w.Player,shape,hit);
                Assert.AreEqual(1,w.Exploration.BrushFinds);
                Assert.IsFalse(w.Exploration.Patches[0].Trace);
                yield return Frame("rim-recovered");
                var detail = GameObject.Find("Rock detail").GetComponent<RectTransform>();
                var bounds = detail.rect;
                bounds.position += detail.anchoredPosition;
                Assert.IsFalse(host.Hud.OverlapsMineFeedback(bounds), "Spring reward covers mining income.");
                Assert.Greater(mesh.vertexCount,0,"The used spring should still be visible");
                CollectionAssert.DoesNotContain(mesh.colors32,new Color32(255,255,255,255));
            }
            finally { GameBootstrap.TestMode=before; }
        }

        [UnityTest]
        public IEnumerator OilHintWaitsForARevealedDropAfterJoining()
        {
            bool prior = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                w.RestoreStage(11, false, 800, -60000, 0);
                w.ResumeCargoRun(null);
                yield return new WaitForSecondsRealtime(1.1f);
                GameObject.Find("Observe mine").GetComponent<Button>().onClick.Invoke();
                yield return StagePlayWait.AfterDeparture(host);
                Assert.False(host.Hud.Front.StageHubOpen);
                Assert.NotNull(GameObject.Find("Watching crew"));
                host.SetSpeed(.1f);
                var scan = (System.Collections.Generic.List<DigFind>)w.LocalFinds;
                // Synthetic scan results on the same revealed rock as the dot test.
                // Keep this independent of procedural oil placement and camera zoom.
                const int x = 1203, y = -17;
                bool OilVisible()
                {
                    var detail = GameObject.Find("Rock detail");
                    return detail != null && detail.GetComponentInChildren<Text>().text.Contains("검은 방울");
                }
                host.CameraCtl.LookAt(12, -.15);
                yield return Frame("survey-watch");
                Assert.True(w.DispatchOnly && w.StageBaseDepth >= 600);
                Assert.IsFalse(OilVisible());
                GameObject.Find("Join field").GetComponent<Button>().onClick.Invoke();
                host.CameraCtl.LookAt(12, -.15);
                yield return Frame("survey-empty");
                Assert.False(w.DispatchOnly);
                Assert.True(host.TerrainView.CanShowClue(x, y) && w.Terrain.IsSolid(x, y));
                Assert.False(OilVisible());
                for (int i = 0; i < 12 && !OilVisible(); ++i)
                {
                    scan.Clear();
                    scan.Add(new DigFind(x, y, FindKind.Oil));
                    yield return null;
                }
                Assert.True(OilVisible(), "A revealed, intact drop in the joined field needs an actionable label");
                Assert.Zero(w.OilSamplesUsed);
                Assert.AreEqual(-1, host.TutorialStep);
                yield return Frame("survey-drop");
            }
            finally { GameBootstrap.TestMode = prior; }
        }

        [UnityTest]
        public IEnumerator FindsMatchWorldDotsAndClearWithTheRock()
        {
            bool before = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0; i<24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                host.SetSpeed(.1f);
                host.CameraCtl.LookAt(12,-.15);
                yield return Frame("clue-ready");
                // Neither coordinate is an art-dot boundary.
                const int x=1203, y=-17;
                Assert.IsTrue(w.Terrain.IsSolid(x,y));
                var scan = (System.Collections.Generic.List<DigFind>)w.LocalFinds;
                var rock = GameObject.Find("Rock traces");
                var mesh = rock.GetComponent<MeshFilter>().sharedMesh;
                var draw = rock.GetComponent<MeshRenderer>();
                Assert.Less(draw.sortingOrder,host.TerrainView.SortingOrder+2);
                Assert.IsFalse(GameObject.Find("Rock clues").GetComponent<CanvasGroup>().blocksRaycasts);
                for(int zoom=0;zoom<host.CameraCtl.ZoomPixelsPerCell.Length;zoom++)
                {
                    host.CameraCtl.ZoomIndex=zoom;
                    var find = new DigFind(x,y,FindKind.Fossil);
                    for(int i=0;i<8;++i) { scan.Clear(); scan.Add(find); yield return null; }
                    Assert.IsTrue(draw.enabled && HasDot(mesh,x,y),"Lost the target at zoom "+zoom);
                    var cam=host.CameraCtl.Cam;
                    var p=mesh.vertices[0];
                    float width=cam.WorldToScreenPoint(p+Vector3.right*WorldArtGrid.DotMeters*4).x
                        -cam.WorldToScreenPoint(p).x;
                    Assert.AreEqual(host.CameraCtl.PixelsPerCell*WorldArtGrid.CellsPerDot*4,width,.02f);
                }
                foreach(var kind in new[]{FindKind.Seam,FindKind.Spring,FindKind.Cavern,FindKind.Crystal,FindKind.Oil})
                {
                    scan.Clear();
                    scan.Add(new DigFind(x,y,kind));
                    yield return null;
                    Assert.IsTrue(HasDot(mesh,x,y),kind.ToString());
                }
                w.Terrain.RemoveCell(x,y);
                scan.Clear(); scan.Add(new DigFind(x,y,FindKind.Fossil));
                yield return null;
                Assert.IsFalse(HasDot(mesh,x,y),"A stale scan must not leave a mark in air");
            }
            finally { GameBootstrap.TestMode = before; }
        }

        private static DigFind Tip(GameWorld w,int sign,int count)
        {
            w.TickExploration(1);
            foreach (var find in w.LocalFinds)
                if (find.Side.Sign==sign && find.Side.Remaining==count) return find;
            Assert.Fail($"No trace at side {sign}, {count}");
            return default;
        }

        private static IEnumerator Click(GameWorld w, DigFind f)
        {
            double x=(f.X+.5)*.01, y=(f.Y+.5)*.01;
            var p=w.Player;
            Assert.IsTrue(StageDigAim.Resolve(w,p,x,y,out var tx,out var ty,out _,out _,out _));
            Assert.NotNull(p.EnqueueAimedMine(tx,ty,x,y));
            float limit=Time.realtimeSinceStartup+15;
            while ((p.PendingCount>0 || p.IsSwinging) && Time.realtimeSinceStartup<limit)
                yield return null;
            Assert.IsFalse(w.Terrain.IsSolid(f.X,f.Y),p.LastFailKey);
            Assert.AreEqual(f.X,w.LastFind.X);
        }

        [UnityTest]
        public IEnumerator LanternExtendsDetectionWithoutPaintingOverFog()
        {
            bool before=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w=host.World;
                w.RestoreStage(2, false, 540, -300, 0);
                w.Wallet.Earn(1_000_000);
                var pack = PlayerTraining.Nodes(PlayerPage.Backpack);
                Assert.IsTrue(w.BuyTraining(pack[0]));
                Assert.IsTrue(w.BuyTraining(pack[1]));
                w.StartStage();
                yield return new WaitForSecondsRealtime(1f);
                Assert.AreEqual(50,w.LanternScanPercent);
                var rock=GameObject.Find("Rock traces").GetComponent<MeshRenderer>();
                Assert.Less(rock.sortingOrder,host.TerrainView.SortingOrder+2);
                host.CameraCtl.LookAt(25,-5);
                host.SetSpeed(.1f);
                const int x=2503, y=-510;
                var scan=(System.Collections.Generic.List<DigFind>)w.LocalFinds;
                for(int i=0;i<25;++i)
                {
                    scan.Clear();
                    scan.Add(new DigFind(x,y,FindKind.Seam));
                    scan.Add(new DigFind(x+55,y,FindKind.Fossil));
                    yield return null;
                }
                Assert.IsTrue(w.Terrain.IsSolid(x,y) && w.Terrain.IsSolid(x+55,y));
                Assert.IsFalse(host.TerrainView.CanShowClue(x,y));
                Assert.IsFalse(host.TerrainView.CanShowClue(x+55,y));
                var mesh=rock.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsFalse(HasDot(mesh,x,y));
                Assert.IsFalse(HasDot(mesh,x+55,y));
                yield return Frame("lantern");
            }
            finally { GameBootstrap.TestMode=before; }
        }

        [UnityTest]
        public IEnumerator OnlyContinuousExposedOreGetsTheVeinAndPayment()
        {
            bool before=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w=host.World;
                if (w.StagePhase==StagePhase.Hub) w.StartStage();
                var p=w.Player;
                w.Nav.NodeOfFoot(12,0,out int nx,out int ny);
                p.Motor.Teleport(w.Nav,nx,ny);
                host.CameraCtl.LookAt(12,0);
                byte copper=w.Defs.Materials.IdOf("CopperOre");
                long x=DMath.CellOfMeters(p.Motor.X);
                w.Terrain.BeginBatch();
                try { w.Terrain.ReplaceCell(x,-1,copper); }
                finally { w.Terrain.EndBatch(); }
                yield return new WaitForSecondsRealtime(.8f);
                var traces=GameObject.Find("Rock clues").GetComponent<RockTraceGraphic>();
                Assert.Zero(traces.ExposedVeins, "An isolated fleck is ordinary cargo");
                w.Terrain.BeginBatch();
                try
                {
                    for (int y=-1;y>=-64;y--)
                        for (int i=-8;i<=8;i++)
                            w.Terrain.ReplaceCell(x+i+y/6,y,copper);
                }
                finally { w.Terrain.EndBatch(); }
                yield return Frame("copper-face");
                Assert.AreEqual(1,traces.ExposedVeins);
                var prior=w.Wallet.BalanceCents;
                Assert.NotNull(p.EnqueueAimedMine(x,-1,(x+.5)*.01,-.005));
                float limit=Time.realtimeSinceStartup+10;
                while ((p.PendingCount>0 || p.IsSwinging) && Time.realtimeSinceStartup<limit) yield return null;
                Assert.AreEqual(FindKind.Vein,w.LastFind.Kind);
                Assert.Greater(w.Wallet.BalanceCents,prior);
                Assert.IsTrue(p.Backpack.IsEmpty);
                yield return Frame("copper-paid");
                Assert.AreEqual("+" + UiFmt.Money(w.Wallet.BalanceCents - prior),
                    GameObject.Find("Vein income").GetComponent<Text>().text);
            }
            finally { GameBootstrap.TestMode=before; }
        }

        [UnityTest]
        public IEnumerator NewPlayerCanFollowAColoredFractureWithTheOrdinaryPick()
        {
            bool before=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w=host.World;
                if(w.StagePhase==StagePhase.Hub) w.StartStage();
                yield return new WaitForSecondsRealtime(.85f);
                var left=Tip(w,-1,3);
                var right=Tip(w,1,3);
                Assert.AreNotEqual(left.Side.Wet,right.Side.Wet);
                Assert.Zero(w.Crew.Count);
                Assert.Zero(w.LeftVeinFinds+w.RightVeinFinds);
                yield return Frame("first-choice");
                var layer=GameObject.Find("Rock clues");
                Assert.IsFalse(layer.GetComponent<CanvasGroup>().blocksRaycasts);
                var traces=layer.GetComponent<RockTraceGraphic>();
                Assert.AreEqual(1,traces.AmberTips);
                Assert.AreEqual(1,traces.WetTips);
                var rock=GameObject.Find("Rock traces");
                Assert.IsTrue(rock.GetComponent<MeshRenderer>().enabled);
                var stamp=rock.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsTrue(HasDot(stamp,left.X,left.Y));
                Assert.IsTrue(HasDot(stamp,right.X,right.Y));
                int payments=0;
                var prior=w.Wallet.BalanceCents;
                var sales=w.Sales.SalesCount;
                w.VeinPaid+=(x,y,r)=>payments++;
                var dry=left.Side.Wet ? right : left;
                int sign=dry.Side.Sign;
                for (int i=3;i>=1;i--)
                {
                    var f=Tip(w,sign,i);
                    yield return Click(w,f);
                    Assert.AreEqual(4-i,payments);
                    Assert.IsTrue(w.Player.Backpack.IsEmpty);
                    Assert.Greater(w.Wallet.BalanceCents,prior);
                    prior=w.Wallet.BalanceCents;
                    if(i==3)
                    {
                        yield return Frame("second-glint");
                        var feedback=GameObject.Find("Vein income").GetComponent<Text>();
                        StringAssert.StartsWith("+",feedback.text);
                        StringAssert.DoesNotContain("kg",feedback.text);
                        Assert.IsFalse(feedback.raycastTarget);
                    }
                }
                Assert.IsTrue(w.Terrain.IsSolid(left.Side.Wet?left.X:right.X,left.Side.Wet?left.Y:right.Y));
                Assert.Positive(w.SideVeinCells);
                Assert.AreEqual(3,w.LeftVeinFinds+w.RightVeinFinds);
                yield return Frame("opened-pocket");
                Assert.Zero(traces.AmberTips);
                Assert.AreEqual(1,traces.WetTips);
                for (int i=3;i>=1;i--)
                    yield return Click(w,Tip(w,-sign,i));
                Assert.AreEqual(6,payments);
                Assert.IsTrue(w.Player.Backpack.IsEmpty);
                Assert.AreEqual(sales,w.Sales.SalesCount);
                Assert.Greater(w.Wallet.BalanceCents,prior);
                Assert.AreEqual(1,w.Exploration.Springs);
                Assert.AreEqual(3,w.LeftVeinFinds);
                Assert.AreEqual(3,w.RightVeinFinds);
                Assert.IsNull(GameObject.Find("NestRoom"));
                Assert.IsFalse(host.Hud.Front.ColonyMapOpen);
                Assert.IsFalse(w.DevToolsUsed);
                yield return Frame("both-ways");
            }
            finally { GameBootstrap.TestMode=before; }
        }
    }
}
