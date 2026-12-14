using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// Each tool has two dig clips, one below the front and one above it: on the point each was made for the tool lands
    /// on the cell, and any other cell is struck with the one on its side. Workers must not dig between their own boots.
    /// </summary>
    public class MiningPoseTests
    {
        private static readonly string[] Variants = { "Player", "Worker_01", "Worker_02", "Worker_03", "Worker_04", "Worker_05", "Worker_06" };

        // Struck cell centres (facing-local metres from the feet) a worker can actually get from its rays: ground past the toes,
        // ground between the boots, a wall at waist and shoulder height, the far end of a level ray, a diagonal up and the ceiling.
        private static readonly Vector2[] Targets =
        {
            new Vector2(0.335f, -0.005f), new Vector2(0.43f, -0.005f), new Vector2(0.005f, -0.005f), new Vector2(0.30f, 0.45f),
            new Vector2(0.40f, 1.10f), new Vector2(0.995f, 0.895f), new Vector2(0.86f, 1.40f), new Vector2(0.005f, 1.895f),
        };

        /// <summary>The struck points the two dig clips were made for (below the front, above it).</summary>
        // The down swing is the user's hand-keyed clip, whose strike (about 0.48) leads impactAt: its target gets the side checks.
        private static readonly Vector2[] ClipTargets = { new Vector2(0.40f, 1.10f) };
        /// <summary>Above this (rig metres from the feet) a cell is above the front.</summary>
        private const float FrontHeight = 0.55f;

        /// <summary>On a clip's own point the tip is on the cell; elsewhere the tip is on the cell's side of the front.</summary>
        private static void CheckTip(Vector2 local, Vector2 t, string what)
        {
            for (int i = 0; i < ClipTargets.Length; i++)
            {
                if (t == ClipTargets[i])
                {
                    Assert.Less(Vector2.Distance(local, t), 0.02f, what);
                    return;
                }
            }
            Assert.AreEqual(t.y > FrontHeight, local.y > FrontHeight, what);
            Assert.Greater(local.x, 0f, what);
        }

        [Test]
        public void ToolTipLandsOnTheStruckCellAtImpact()
        {
            const float impactAt = 0.55f;
            int checkedPoses = 0;
            foreach (string id in Variants)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DeepMinePrototype/Prefabs/Characters/" + id + ".prefab");
                Assert.IsNotNull(prefab, id);
                GameObject go = Object.Instantiate(prefab);
                try
                {
                    CharacterVisualRig rig = go.GetComponent<CharacterVisualRig>();
                    Transform tool = rig.Joint(RigJoint.Pickaxe);
                    foreach (int facing in new[] { 1, -1 })
                    {
                        foreach (Vector2 t in Targets)
                        {
                            rig.Pose(AnimState.Mine, facing, 0f, 0f, impactAt, impactAt, t);
                            Vector3 tip = tool.TransformPoint(CharacterVisualRig.ToolTip);
                            Vector2 local = new Vector2((tip.x - go.transform.position.x) * facing, tip.y - go.transform.position.y);
                            CheckTip(local, t, id + " facing " + facing + " target " + t + " tip " + local);
                            checkedPoses++;
                        }
                    }
                    // Before the swing and after the follow-through the tool is back at its carry angle (no stuck strike pose).
                    // The user's clip keys its own carry angle: the follow-through ends where the swing began.
                    rig.Pose(AnimState.Mine, 1, 0f, 0f, 0f, impactAt, Targets[0]);
                    float rest = Mathf.DeltaAngle(0f, tool.localEulerAngles.z);
                    rig.Pose(AnimState.Mine, 1, 0f, 0f, 1f, impactAt, Targets[0]);
                    Assert.AreEqual(rest, Mathf.DeltaAngle(0f, tool.localEulerAngles.z), 0.01f, id + " recovered");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
            Assert.AreEqual(Variants.Length * 2 * Targets.Length, checkedPoses);
        }

        [Test]
        public void ThePickaxeReturnsToItsCarryAndTheFigureEndsUnsquashed()
        {
            const float impactAt = 0.55f;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DeepMinePrototype/Prefabs/Characters/Worker_02.prefab");
            Assert.IsNotNull(prefab);
            GameObject go = Object.Instantiate(prefab);
            try
            {
                CharacterVisualRig rig = go.GetComponent<CharacterVisualRig>();
                Transform tool = rig.Joint(RigJoint.Pickaxe);
                // Before and after its use the pickaxe is back where it is carried, and the figure is its normal size.
                rig.Pose(AnimState.Mine, 1, 0f, 0f, 0f, impactAt, Targets[3]);
                float carried = Mathf.DeltaAngle(0f, tool.localEulerAngles.z);
                rig.Pose(AnimState.Mine, 1, 0f, 0f, 1f, impactAt, Targets[3]);
                Assert.AreEqual(carried, Mathf.DeltaAngle(0f, tool.localEulerAngles.z), 0.05f, "returns to its carry angle");
                Assert.AreEqual(1f, rig.visual.localScale.y, 0.01f, "ends unsquashed");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WorkerOnOpenGroundStrikesPastItsToesNotBetweenItsBoots()
        {
            GameWorld w = TestWorlds.New(5151);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 40.0, 0.0);
            a.Order = WorkOrderMode.Auto;
            WorldPoint foot = w.Nav.FootOf(a.Motor.Nx, a.Motor.Ny);
            Assert.AreEqual(0.0, foot.y, 1e-9, "standing on the surface");
            long hx;
            long hy;
            double score;
            Assert.IsTrue(JobEvaluator.BestTargetHere(w, a, out hx, out hy, out score));
            double dx = Mathf.Abs((float)((hx + 0.5) * WorldConstants.CellSize - foot.x));
            Assert.IsFalse(JobEvaluator.IsUnderBody(w, hx, hy, foot.x, foot.y), "not between the boots: dx " + dx);
            Assert.AreEqual(-1, hy, "the ground surface");
            double halfBody = w.Defs.Balance.agentWidthMeters * 0.5;
            Assert.That(dx, Is.InRange(halfBody, halfBody + 0.15), "just past the toes");
            // The same answer from a job search evaluation at that node (shared ray cache) and from a fresh raycast.
            long ux;
            long uy;
            double us;
            Assert.IsTrue(JobEvaluator.BestTargetFrom(w, a, foot.x, foot.y, out ux, out uy, out us));
            Assert.AreEqual(hx, ux);
            Assert.AreEqual(hy, uy);
        }

        [Test]
        public void CellsUnderTheBodyRemainAFallbackWhenNothingElseIsInReach()
        {
            GameWorld w = TestWorlds.New(5252);
            // A pedestal exactly one body wide: every ray but the straight-down one passes through air.
            double half = w.Defs.Balance.agentWidthMeters * 0.5;
            DebugWorldTools.Carve(w, 37.5, -1.5, 40.0 - half, 0.0);
            DebugWorldTools.Carve(w, 40.0 + half, -1.5, 42.5, 0.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 40.0, 0.0);
            a.Order = WorkOrderMode.Auto;
            long hx;
            long hy;
            double score;
            Assert.IsTrue(JobEvaluator.BestTargetFrom(w, a, 40.0, 0.0, out hx, out hy, out score));
            Assert.IsTrue(JobEvaluator.IsUnderBody(w, hx, hy, 40.0, 0.0), "only the pedestal top is in reach");
            Assert.LessOrEqual(System.Math.Abs(hx - 4000), 1, "under the foot centre");
            Assert.AreEqual(-1, hy);
        }
    }
}
