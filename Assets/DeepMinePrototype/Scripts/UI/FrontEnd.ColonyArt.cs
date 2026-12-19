using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Real cargo and a short trace of the first loaded crossing of a player's passage.</summary>
    internal sealed class ColonyStageArt : MonoBehaviour
    {
        private const float Dot = WorldArtGrid.DotMeters;
        private const int Dark = 0x211C30, Copper = 0xA96845, Gold = 0xFFE891, Ice = 0x83DDF6, Rail = 0x6FF2EA;
        private GameWorld world;
        private Batch moving;
        private PassageVisit seenPass;
        private float passUntil;
        private double seenArrival;
        private int arrivalLayer;
        private float arrivalUntil;
        internal bool ShowingDelivery => world.ContinuousMining && world.StageNumber == arrivalLayer &&
            world.RelayLoads > 0 && Time.unscaledTime < arrivalUntil;
        internal bool HasPlayerStrike { get; private set; }
        internal double StrikeX { get; private set; }
        internal double StrikeY { get; private set; }
        internal int StrikeRun { get; private set; }
        internal int StrikeStage { get; private set; }

        internal void Init(IGameUiHost host)
        {
            world = host.World;
            seenPass = world.LatestPassage;
            seenArrival = world.RelayArrivedAt;
            world.Struck += NoteStrike;
        }

        private void NoteStrike(Agent agent, MiningShape shape, StrikeResult result)
        {
            if (!agent.IsPlayer || result.Removed <= 0) return;
            // This is a visual pointer to the player's own latest successful
            // stroke. Automated strikes must never move it away from the player.
            HasPlayerStrike = true;
            StrikeRun = world.StageRuns;
            StrikeStage = world.StageNumber;
            StrikeX = (shape.CenterX + .5) * WorldConstants.CellSize;
            StrikeY = (shape.CenterY + .5) * WorldConstants.CellSize;
        }

        private void OnDisable() => moving?.Hide();

        private void OnDestroy()
        {
            if (world != null) world.Struck -= NoteStrike;
            moving?.Release();
        }

        internal void Draw(bool active)
        {
            // The sled's position follows simulation time. Keep the arrival
            // acknowledgement readable even at 10x and never replay a load.
            if (seenArrival != world.RelayArrivedAt)
            {
                seenArrival = world.RelayArrivedAt;
                arrivalLayer = world.StageNumber;
                arrivalUntil = seenArrival >= 0 && world.RelayLoads > 0 ? Time.unscaledTime + 2.25f : 0f;
            }
            if (seenPass != world.LatestPassage)
            {
                seenPass = world.LatestPassage;
                passUntil = active ? Time.unscaledTime + 1.65f : 0f;
            }
            bool sled = world.ContinuousMining && world.RelayActive;
            if (!active || !isActiveAndEnabled || PixelCapture.Isolate ||
                RenderMaterials.Unlit == null || (world.Crew.Count == 0 && !sled && !ShowingDelivery))
            {
                moving?.Hide();
                return;
            }
            if (moving == null) moving = new Batch("Ore in transit", 184);
            moving.Begin();
            if (seenPass != null && passUntil > Time.unscaledTime && !DeviceSettings.ReduceMotion)
                DrawTracks(seenPass.Feet, passUntil - Time.unscaledTime);
            if (sled) DrawSupplySled(world.RelayX, world.RelayY);
            if (ShowingDelivery) DrawSupplyArrival();
            foreach (var worker in world.Crew.Workers)
            {
                if (worker.StageHidden || !worker.Visible || worker.StageOut) continue;
                bool assisted = world.ContinuousMining && worker.IsSwinging && world.IsExpressDigging(worker);
                if (!assisted && worker.Backpack.IsEmpty) continue;
                RenderView.PoseOf(worker, world, out double px, out double py, out _, out int facing);
                int side = facing > 0 ? -1 : 1;
                if (assisted)
                {
                    // A three-dot glint on the tool side, opposite the cargo.
                    // No label, pulse, extra light or marks through the wall.
                    double x = px - side * .45, y = py + .65;
                    if (Clear(x, y))
                    {
                        Vector3 at = GameBootstrap.Origin.ToUnity(x, y, 0);
                        moving.Box(at.x, at.y, -1, 0, 3, 1, Rail);
                        moving.Box(at.x, at.y, 0, -1, 1, 3, Rail);
                        moving.Box(at.x, at.y, 0, 0, 1, 1, 0xFFF7DF);
                    }
                    if (worker.Backpack.IsEmpty) continue;
                }
                bool fast = world.ContinuousMining && world.IsExpress(worker);
                int cargo = fast ? Rail : worker.IsPorter ? Ice : Gold;
                if (Clear(px + .4 * side, py + .58))
                {
                    // The load follows its actual carrier, including a hand-off.
                    Vector3 pos = GameBootstrap.Origin.ToUnity(px + side * .42, py + .6, 0);
                    moving.Box(pos.x, pos.y, -3, -2, 6, 4, Dark);
                    moving.Box(pos.x, pos.y, -2, -1, 4, 3, Copper);
                    moving.Box(pos.x, pos.y, -2, 1, 3, 2, cargo);
                    if (worker.Backpack.Fill01 >= .5f) moving.Box(pos.x, pos.y, 0, 2, 2, 2, cargo);
                    if (fast)
                    {
                        moving.Box(pos.x, pos.y, -1, 1, 2, 1, 0xFFF7DF);
                        if (!DeviceSettings.ReduceMotion) DrawSlipstream(worker.Motor, pos);
                    }
                }
            }
            moving.End();
        }

        // A bound supply crate on steel runners. All the parts travel
        // together at the real cable position, behind people and under rock.
        private void DrawSupplySled(double x, double y)
        {
            var at = GameBootstrap.Origin.ToUnity(x, y, 0);
            void DotBox(int left, int bottom, int width, int height, int ink) =>
                moving.Box(at.x, at.y, left, bottom, width, height, ink);
            DotBox(-7, 0, 14, 3, Dark);
            DotBox(-8, 1, 16, 3, Dark);
            DotBox(-7, 2, 14, 1, Ice);
            DotBox(-6, 1, 12, 1, 0x476288);
            DotBox(-6, 3, 12, 9, Dark);
            DotBox(-5, 4, 10, 7, Copper);
            DotBox(-5, 4, 10, 2, 0x734634);
            DotBox(-5, 8, 10, 1, Dark);
            DotBox(-5, 10, 10, 1, Gold);
            DotBox(-2, 11, 4, 3, Dark);
            DotBox(-1, 12, 2, 1, Ice);
            DotBox(-2, 4, 4, 7, Dark);
            DotBox(-1, 4, 2, 7, Rail);
            DotBox(-2, 6, 4, 3, 0x206B71);
            DotBox(-1, 7, 2, 1, 0xFFF7DF);
        }

        private void DrawSupplyArrival()
        {
            var post = world.StageSalePoint;
            if (post == null || post.id != world.StagePostId) return;
            var at = GameBootstrap.Origin.ToUnity(post.x, post.y, 0);
            byte alpha = DeviceSettings.ReduceMotion ? (byte)230 :
                (byte)Mathf.Clamp((arrivalUntil - Time.unscaledTime) * 360f, 0f, 230f);
            // Small matching signal lamps at the receiving post leave its
            // centre and the miners' faces clear while the next sled departs.
            for (int side = -1; side <= 1; side += 2)
            {
                int x = 13 * side;
                moving.Box(at.x, at.y, x - 2, 25, 4, 7, Dark, alpha);
                moving.Box(at.x, at.y, x - 1, 26, 2, 5, Rail, alpha);
                moving.Box(at.x, at.y, x - 1, 29, 2, 1, 0xFFF7DF, alpha);
            }
        }

        // Two one-dot strokes follow the carrier's actual approach, including
        // vertical mine shafts. They share the cargo's terrain clipping.
        private void DrawSlipstream(AgentMotor motor, Vector3 pos)
        {
            double dx = motor.X - motor.DrawFromX, dy = motor.Y - motor.DrawFromY;
            if (double.IsNaN(dx) || double.IsNaN(dy) || dx * dx + dy * dy < .000001) return;
            if (System.Math.Abs(dy) > System.Math.Abs(dx))
            {
                moving.Box(pos.x, pos.y, -2, dy > 0 ? -8 : 4, 1, 5, Rail, 215);
                moving.Box(pos.x, pos.y, 1, dy > 0 ? -6 : 4, 1, 3, 0xFFF7DF, 190);
            }
            else
            {
                moving.Box(pos.x, pos.y, dx > 0 ? -9 : 4, 1, 5, 1, Rail, 215);
                moving.Box(pos.x, pos.y, dx > 0 ? -7 : 4, -1, 3, 1, 0xFFF7DF, 190);
            }
        }

        private void DrawTracks(int[] feet, float remaining)
        {
            // One quiet pair of heel/toe marks per stride, under the actors.
            // Wall-clock lifetime keeps the acknowledgement readable at 10x.
            byte alpha = (byte)Mathf.Clamp(remaining * 380f, 0, 228);
            int tx = 0, ty = 0, side = -1;
            for (int i=0; i<feet.Length; i+=2)
            {
                int x = feet[i], y = feet[i+1];
                if (i > 0 && (x-tx)*(x-tx) + (y-ty)*(y-ty) < 13*13) continue;
                tx = x; ty = y;
                double mx = .01*x, my = .01*y + .06;
                if (!Clear(mx, my)) continue;
                Vector3 pos = GameBootstrap.Origin.ToUnity(mx, my, 0);
                moving.Box(pos.x, pos.y, -1, side, 3, 1, Copper, alpha);
                moving.Box(pos.x, pos.y, 0, side + 1, 2, 1, Gold, alpha);
                side = -side;
            }
        }

        private bool Clear(double x, double y) => !world.Terrain.IsSolid(DMath.CellOfMeters(x), DMath.CellOfMeters(y));

        private sealed class Batch
        {
            private readonly Mesh mesh;
            private readonly MeshRenderer renderer;
            private readonly List<Vector3> positions = new List<Vector3>(512);
            private readonly List<Color32> colors = new List<Color32>(512);
            private readonly List<int> indices = new List<int>(768);

            internal Batch(string name, int order)
            {
                var root = new GameObject(name);
                mesh = new Mesh { name = name };
                mesh.MarkDynamic();
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = root.AddComponent<MeshRenderer>();
                // Plain mesh vertices have no per-sprite flip or tint data.
                // The flat vertex-colour pass preserves their RGBA and clips
                // only solid terrain (stencil bit 1), leaving back walls open.
                renderer.sharedMaterial = RenderMaterials.Silhouette ?? RenderMaterials.Unlit;
                var block = new MaterialPropertyBlock();
                block.SetTexture("_MainTex", Texture2D.whiteTexture);
                renderer.SetPropertyBlock(block);
                renderer.sortingOrder = order;
            }

            internal void Begin()
            {
                positions.Clear();
                colors.Clear();
                indices.Clear();
            }

            internal void Box(float x, float y, int left, int bottom, int width, int height, int rgb, byte alpha = 255)
            {
                float x0 = x + left * Dot, y0 = y + bottom * Dot;
                Quad(x0, y0, 0, height * Dot, width * Dot, 0, rgb, alpha);
            }

            private void Quad(float x, float y, float ux, float uy, float vx, float vy, int rgb, byte alpha)
            {
                int i = positions.Count;
                if (i >= 60000) return;
                Color32 color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);
                positions.Add(new Vector3(x, y));
                positions.Add(new Vector3(x + ux, y + uy));
                positions.Add(new Vector3(x + ux + vx, y + uy + vy));
                positions.Add(new Vector3(x + vx, y + vy));
                colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
                indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
            }

            internal void End()
            {
                if (positions.Count == 0) { Hide(); return; }
                mesh.Clear();
                mesh.SetVertices(positions);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices, 0);
                renderer.enabled = true;
            }

            internal void Hide() { if (renderer != null && renderer.enabled) renderer.enabled = false; }

            internal void Release()
            {
                if (renderer != null) Destroy(renderer.gameObject);
                Destroy(mesh);
            }
        }
    }
}
