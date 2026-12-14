using UnityEngine;

namespace DeepMine
{
    /// <summary>Read the authored clips after posing and draw the joints on one shared dot grid.</summary>
    internal sealed class MinerDotView
    {
        private readonly MinerFrameAtlas atlas;
        private readonly int slot, variant;
        private readonly SpriteRenderer display;
        private readonly CharacterVisualRig rig;
        private MinerDots.Pose last;
        // Poses are drawn serially on the main thread. SetPixels32 copies the completed frame.
        private static readonly Color32[] work = new Color32[MinerFrameAtlas.Size * MinerFrameAtlas.Size];

        internal MinerDotView(CharacterVisualRig rig, MinerFrameAtlas atlas, int variant)
        {
            this.rig = rig;
            this.atlas = atlas;
            this.variant = variant;
            slot = atlas.Reserve(out Sprite sprite);
            var go = new GameObject("Dot miner");
            go.transform.SetParent(rig.transform, false);
            display = go.AddComponent<SpriteRenderer>();
            display.sprite = sprite;
            // Keep the source joints, grip, bounds and tool visibility for the animation solver.
            // Flash, fading, occlusion and the sorting group operate on the composite sprite.
            foreach (SpriteRenderer part in rig.renderers) part.forceRenderingOff = true;
            rig.renderers = new[] { display };
        }

        internal void Update(AnimState state, int facing, float time)
        {
            bool left = facing < 0;
            if (display.flipX != left) display.flipX = left;
            Vector3 dots = new Vector3(left ? -MinerFrameAtlas.Ppu : MinerFrameAtlas.Ppu, MinerFrameAtlas.Ppu, 1);
            Matrix4x4 toDots = Matrix4x4.Scale(dots) * rig.transform.worldToLocalMatrix;
            Vector2Int Point(Vector3 world)
            {
                Vector3 q = toDots.MultiplyPoint3x4(world);
                return new Vector2Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y));
            }
            Vector2Int Joint(RigJoint j) => Point(rig.Joint(j).position);

            MinerDots.Pose p = default;
            p.Hip = Joint(RigJoint.Pelvis);
            p.Head = Joint(RigJoint.Helmet) - new Vector2Int(0, 6);
            p.NearFoot = Joint(RigJoint.NearBoot);
            p.FarFoot = Joint(RigJoint.FarBoot);
            // The rest clip places both ankle pivots 2.4 dots off centre. Round outwards
            // when planted so a pair of four-dot boots does not read as a single block.
            if (state == AnimState.Idle || state == AnimState.Ride)
            {
                p.NearFoot = MinerDots.Standing.NearFoot;
                p.FarFoot = MinerDots.Standing.FarFoot;
            }
            p.NearHand = Joint(RigJoint.NearHand);
            p.FarHand = Joint(RigJoint.FarHand);
            p.NearElbow = Joint(RigJoint.NearForearm);
            p.FarElbow = Joint(RigJoint.FarForearm);
            p.Back = state == AnimState.Ladder;
            p.Tool = rig.toolRenderer.enabled;
            p.Behind = p.Tool && rig.toolRenderer.sortingOrder == RigSortOrder.ToolBehindHead;
            p.Blink = state == AnimState.Idle && (time + variant * .37f) % 3.65f > 3.53f;
            p.Sway = Mathf.Clamp(Joint(RigJoint.AntennaFar).x - p.Head.x + 5, -1, 1);
            if (p.Tool)
            {
                Transform tool = rig.Joint(RigJoint.Pickaxe);
                p.Socket = Point(tool.TransformPoint(.36f, .38f, 0));
                p.Corner = Point(tool.TransformPoint(.18f, .52f, 0));
                p.Tip = Point(tool.TransformPoint(rig.SwingTip));
            }
            if (p.Same(last)) return;
            last = p;
            System.Array.Clear(work, 0, work.Length);
            var miner = new MinerDots(work, MinerFrameAtlas.Size, MinerFrameAtlas.PivotX, MinerFrameAtlas.PivotY, variant);
            miner.Draw(p);
            atlas.Write(slot, work);
        }
    }
}
