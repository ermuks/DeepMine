using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    public sealed class MiningExpressionTests
    {
        private static void Capture(string name)
        {
            var dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrWhiteSpace(dir)) ViewSize.Capture(Path.Combine(dir, name + ".png"));
        }

        private static string Eyes(CharacterVisualRig rig) =>
            rig.Joint(RigJoint.Head).GetComponent<SpriteRenderer>().sprite.name;

        [UnityTest]
        public IEnumerator TitleReactsInPairsAndMiningUsesIndividualFacesAtTenTimesSpeed()
        {
            bool prior = GameBootstrap.TestMode;
            float step = UiTime.FixedStep;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.OpenMainMenu();
                UiTime.FixedStep = 1f / 60f;
                for (int i = 0; i < 8; ++i) yield return null;
                var title = GameObject.Find("Between shifts").GetComponent<AmbientCrew>();
                var actors = title.GetComponentsInChildren<CharacterVisualRig>(true);
                Assert.AreEqual(4, actors.Length);
                var clock = typeof(AmbientCrew).GetField("clock", BindingFlags.Instance | BindingFlags.NonPublic);
                clock.SetValue(title,14.4f);
                yield return null;
                foreach (var rig in actors) StringAssert.EndsWith(".png", Eyes(rig));
                Capture("title-faces");
                if (!DeviceSettings.ReduceMotion)
                {
                    StringAssert.StartsWith("09_Proud", Eyes(actors[0]));
                    StringAssert.StartsWith("02_Smile", Eyes(actors[2]));
                    StringAssert.StartsWith("06_Flustered", Eyes(actors[3]));
                    clock.SetValue(title,16.6f);
                    yield return null;
                    StringAssert.StartsWith("04_Annoyed", Eyes(actors[1]));
                    StringAssert.StartsWith("08_Surprised", Eyes(actors[3]));
                    clock.SetValue(title,17.5f);
                    yield return null;
                    StringAssert.StartsWith("02_Smile", Eyes(actors[1]));
                }

                host.CloseMainMenu();
                var w = host.World;
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                host.SetSpeed(10);
                if (host.IsPaused) host.TogglePause();
                for (int i = 0; i < 5; i++) yield return null;
                host.TogglePause();
                var me = w.Player;
                double x = me.Motor.X, y = me.Motor.Y;
                var worker = DebugWorldTools.SpawnWorker(w, x + 1.1, y);
                worker.StageHidden = false;
                worker.Motor.X = x + 1.1;
                worker.Motor.Y = y;
                worker.Stamina = worker.MaxStamina;
                host.CameraCtl.ZoomIndex = 1;
                host.CameraCtl.LookAt(x + .55, y + .55);
                for (int i = 0; i < 9; i++) yield return null;
                var miners = host.Characters.GetComponentsInChildren<CharacterVisualRig>();
                Assert.AreEqual(2, miners.Length);
                if (miners[0].transform.position.x > miners[1].transform.position.x)
                    (miners[0],miners[1]) = (miners[1],miners[0]);
                void Frame(int frames)
                {
                    for (int j = 0; j < frames; ++j) host.Characters.Tick(1f/60f, 10f);
                }
                me.Stamina = me.MaxStamina * .25f;
                Frame(1);
                StringAssert.StartsWith("04_Annoyed", Eyes(miners[0]));
                me.Stamina = me.MaxStamina * .27f;
                Frame(1);
                StringAssert.StartsWith("04_Annoyed", Eyes(miners[0]));
                me.Stamina = me.MaxStamina * .08f;
                Frame(1);
                StringAssert.StartsWith("03_Tears", Eyes(miners[0]));
                StringAssert.StartsWith("01_Normal", Eyes(miners[1]));

                // Plant and remove a real cell. The fixture grants the tool
                // enough power so these tests are independent of upgrade prices.
                var hit = new StrikeResult(w.Defs.Materials.Count);
                void Strike(Agent miner, string material, int offset)
                {
                    long cx = (long)(x * WorldConstants.CellsPerMeter) + offset;
                    long cy = (long)(y * WorldConstants.CellsPerMeter) - 55;
                    var id = w.Defs.Materials.IdOf(material);
                    w.Terrain.BeginBatch();
                    try
                    {
                        if (!w.Terrain.SetCell(cx,cy,id)) w.Terrain.ReplaceCell(cx,cy,id);
                        Assert.AreEqual(id,w.Terrain.GetMaterial(cx,cy));
                    }
                    finally { w.Terrain.EndBatch(); }
                    var shape = MiningShape.Make(MiningShapeType.Square,1,1,cx,cy,0,-1);
                    w.Mining.Strike(shape, int.MaxValue, miner.Backpack, hit);
                    Assert.AreEqual(id, hit.BestMaterial);
                    w.OnStrikeCompleted(miner,shape,hit);
                }
                Strike(worker,"GoldOre",110);
                Frame(1);
                StringAssert.StartsWith(DeviceSettings.ReduceMotion ? "02_Smile" : "08_Surprised", Eyes(miners[1]));
                StringAssert.StartsWith("03_Tears", Eyes(miners[0]));
                yield return null;
                Capture("mine-find");
                for (int i = 0; i < 4; ++i) yield return null;
                StringAssert.StartsWith(DeviceSettings.ReduceMotion ? "02_Smile" : "08_Surprised", Eyes(miners[1]));
                Frame(26);
                StringAssert.StartsWith("02_Smile", Eyes(miners[1]));
                Capture("mine-smile");
                me.Stamina = 0f;
                Strike(me,"GoldOre",0);
                Strike(me,"Soil",2);
                Frame(28);
                StringAssert.StartsWith("02_Smile", Eyes(miners[0]));
                Strike(me,"GoldOre",4);
                Frame(56);
                StringAssert.StartsWith("07_Sleepy", Eyes(miners[0]));
                StringAssert.StartsWith("01_Normal", Eyes(miners[1]));
                yield return null;
                Capture("mine-spent");
                me.Stamina = me.MaxStamina;
                Frame(1);
                StringAssert.StartsWith("01_Normal", Eyes(miners[0]));
                Frame(90);
                worker.Backpack.CapacityGrams = worker.Backpack.MassGrams + 1;
                Strike(worker,"Soil",112);
                Assert.Greater(worker.Backpack.MassGrams,worker.Backpack.CapacityGrams);
                Frame(1);
                StringAssert.StartsWith("06_Flustered", Eyes(miners[1]));
                w.SellBackpack(worker,null);
                Frame(1);
                StringAssert.StartsWith("02_Smile", Eyes(miners[1]));
                CheckFinds(w, worker);
            }
            finally
            {
                GameBootstrap.TestMode = prior;
                UiTime.FixedStep = step;
            }
        }

        private static void CheckFinds(GameWorld w, WorkerAgent worker)
        {
            var face = new MiningExpressions();
            var hit = new StrikeResult(w.Defs.Materials.Count) { Removed = 1 };
            int run = 0;
            MinerExpression At(string name, int depth)
            {
                face.Bind(w.Player, ++run);
                hit.BestMaterial = w.Defs.Materials.IdOf(name);
                hit.MinCellY = -(long)(depth * WorldConstants.CellsPerMeter);
                face.Strike(w.Defs,0,hit);
                return face.Tick(0f,false);
            }
            Assert.AreEqual(MinerExpression.Normal, At("Stone",8));
            Assert.AreEqual(MinerExpression.Surprised, At("IronOre",8));
            Assert.AreEqual(MinerExpression.Surprised, At("GoldOre",145));
            Assert.AreEqual(MinerExpression.Normal, At("GoldOre",800));
            Assert.AreEqual(MinerExpression.Proud, At("BlueDiamond",800));
            Assert.AreEqual(MinerExpression.Surprised, At("RedDiamond",800));
            face.Sold();
            Assert.AreEqual(MinerExpression.Smile,face.Tick(0f,true));
            face.Bind(worker,run);
            Assert.AreEqual(MinerExpression.Normal,face.Tick(0f,false));
            hit.Reset();
            hit.HardBlocked = 1;
            face.Strike(w.Defs,0,hit);
            Assert.AreEqual(MinerExpression.Angry,face.Tick(0f,false));
            face.Sold();
            Assert.AreEqual(MinerExpression.Smile,face.Tick(0f,false));
            hit.Reset();
            hit.Removed = 1;
            hit.InstantPaid = true;
            hit.InstantCents = 1;
            face.Strike(w.Defs,0,hit);
            Assert.AreEqual(MinerExpression.Surprised,face.Tick(0f,false));
            worker.StageOut = true;
            Assert.AreEqual(MinerExpression.Sleepy,face.Tick(0f,false));
        }
    }
}
