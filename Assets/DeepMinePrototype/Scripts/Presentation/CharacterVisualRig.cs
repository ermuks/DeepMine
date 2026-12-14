using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeepMine
{
    public enum RigJoint
    {
        Pelvis = 0,
        Torso,
        Neck,
        Head,
        Helmet,
        Backpack,
        NearUpperArm,
        NearForearm,
        NearHand,
        FarUpperArm,
        FarForearm,
        FarHand,
        NearUpperLeg,
        NearLowerLeg,
        NearBoot,
        FarUpperLeg,
        FarLowerLeg,
        FarBoot,
        Pickaxe,
        /// <summary>The two feelers on the helmet: drawn parts that trail the head, nothing reaches for them.</summary>
        AntennaFar,
        AntennaNear,
        Count
    }

    /// <summary>How the held tool is used. Each has its own motion: a tool is recognised by how it moves, not only by its sprite.</summary>
    public enum ToolStyle
    {
        /// <summary>Wind up over the shoulder, swing down, bounce off the rock.</summary>
        Pickaxe = 0,
        /// <summary>Aim, push the bit in and lean on it while it rattles, pull back.</summary>
        Drill,
        /// <summary>Level it at the target, brace while it charges, take the recoil of the shot.</summary>
        Laser,
        /// <summary>Crouch, plant it, hop back.</summary>
        Charge,
        /// <summary>Draw it back, drive the blade in, lever the load up, turn it out.</summary>
        Shovel,
        /// <summary>The drill's motion with more weight in it: held lower, braced wider, shaking the whole body.</summary>
        PowerDrill
    }

    /// <summary>
    /// Transform-hierarchy skeleton built from CharacterRig.json by the editor setup tool (one prefab per art variant).
    /// The prefab root is the simulation (foot) position; the Visual child is the flip root (X scale = facing).
    /// Animation is procedural: joint rotations, a few joint offsets and a squash/stretch of the whole figure about its
    /// feet. No Animator, no animation package. It is game animation, not a study of anatomy: poses are pushed, weight
    /// is shown by squash and stretch, and loose parts (head, helmet, backpack) trail the body by a beat.
    /// </summary>
    public sealed class CharacterVisualRig : MonoBehaviour
    {
        public Transform visual;
        public Transform[] joints = new Transform[(int)RigJoint.Count];
        public SpriteRenderer[] renderers;
        public SpriteRenderer toolRenderer;
        public SortingGroup sortingGroup;
        public Vector3[] restPositions;
        /// <summary>By joint: the picture of that part seen from behind (head, helmet, torso, pack, far feeler), null where the same picture serves.</summary>
        public Sprite[] backSprites;
        /// <summary>Keyed by the character clips (Art/CharacterClips): 1 where the tool passes behind the head.</summary>
        public float toolBehindKey;

        private Sprite defaultTool;
        /// <summary>The rig's own pickaxe is in the hand, not a tool picture from the catalog (those keep their older grip and tip).</summary>
        private bool ownTool = true;
        private ToolStyle toolStyle = ToolStyle.Pickaxe;

        /// <summary>Outline thickness in rig units. Set from the zoom so the line stays about a pixel and a half on screen.</summary>
        private float outlineOffset = 0.006f;
        private Color outlineColor = new Color(0.95f, 0.93f, 0.86f, 1f);
        /// <summary>A dark edge one step further out (critique round 3, B2): the mode colour alone vanished at night.</summary>
        private float edgeOffset = 0.009f;
        private Color edgeColor = new Color(0.055f, 0.071f, 0.094f, 1f);
        private const int OutlineCopies = 8;
        /// <summary>Copies per part: eight in the outline's colour, then eight of the dark edge behind them.</summary>
        private const int CopiesPerPart = OutlineCopies * 2;
        private bool flashing;
        private Transform[] outlineRoots;
        private SpriteRenderer[] outlineCopies;
        private SpriteRenderer[] toolOutline;
        private bool outlineOn;

        // One pose = these values. A change of state blends from the pose that was showing to the new one.
        private const int PX = 0;
        private const int PY = 1;
        private const int Lean = 2;
        private const int Head = 3;
        private const int NearUpper = 4;
        private const int NearFore = 5;
        private const int FarUpper = 6;
        private const int FarFore = 7;
        private const int NearThigh = 8;
        private const int NearShin = 9;
        private const int FarThigh = 10;
        private const int FarShin = 11;
        private const int Tool = 12;
        private const int Squash = 13;
        private const int Pack = 14;
        private const int HelmetDy = 15;
        private const int Antenna = 16;
        private const int ValueCount = 17;
        private const float BlendSeconds = 0.12f;
        private readonly float[] want = new float[ValueCount];
        private readonly float[] from = new float[ValueCount];
        private readonly float[] shown = new float[ValueCount];
        private bool posed;
        private AnimState lastState;
        private float lastTime;
        private float blend = 1f;
        private float landAge = 10f;
        private bool toolBehind;
        private bool toolOverShoulder;
        private bool toolHidden;
        /// <summary>The share of a throw that is the wind-up: the stick leaves the hand at this point of it.</summary>
        public const float ThrowWind = 0.28f;
        private int toolOrder;
        private bool toolOrderKnown;
        /// <summary>Optional whole-pixel pose hold for legacy rigs without articulated dot art.</summary>
        public bool OnPixelGrid;
        private MinerDotView dots;

        internal void UseDots(MinerPartAtlas atlas, int variant)
        {
            if (dots != null) return;
            if (jointSprites == null) ComputeReach();
            dots = new MinerDotView(this, atlas, variant, jointSprites);
            defaultTool = toolRenderer.sprite;
            ComputeReach();
        }
        /// <summary>Rig metres from each joint's pivot to the farthest texel that joint turns (its sprite and all below it).</summary>
        private float[] reach;
        private SpriteRenderer[] jointSprites;
        /// <summary>The rotation each joint shows (degrees); valid after the first full pose.</summary>
        private readonly float[] rotShown = new float[(int)RigJoint.Count];
        private bool rotValid;
        /// <summary>
        /// This frame's pose and the one shown: squash, hip x and y, backpack, helmet (rig metres), then the angles of the
        /// Turned joints in that order. Fix round 2 (QA X1): world rigs keep the shown pose whole until some texel would move
        /// PoseStepPixels, then show the exact pose. Rounding each value on its own let the body step up on one frame and the
        /// head turn back on the next, so the same pixels changed and changed back.
        /// </summary>
        private const int FirstTurn = 5;
        private const int PoseCount = 20;
        private readonly float[] pose = new float[PoseCount];
        private readonly float[] held = new float[PoseCount];
        /// <summary>Clip poses: for every RigJoint its offset x, y from rest (rig metres) and its turn (degrees).</summary>
        private const int JointValues = (int)RigJoint.Count * 3;
        private readonly float[] jointPose = new float[JointValues];
        private readonly float[] heldJoint = new float[JointValues];
        private readonly float[] posShownX = new float[(int)RigJoint.Count];
        private readonly float[] posShownY = new float[(int)RigJoint.Count];
        private bool posValid;
        private bool clipPose;
        private byte[] jointMoves;
        private bool heldValid;
        private int heldFacing;
        private double heldBody;
        private double heldRig;
        public const double PoseStepPixels = 1.0;
        private static readonly RigJoint[] Turned =
        {
            RigJoint.Torso, RigJoint.Head, RigJoint.NearUpperArm, RigJoint.NearForearm, RigJoint.FarUpperArm, RigJoint.FarForearm,
            RigJoint.NearUpperLeg, RigJoint.NearLowerLeg, RigJoint.FarUpperLeg, RigJoint.FarLowerLeg, RigJoint.Pickaxe,
            RigJoint.NearBoot, RigJoint.FarBoot, RigJoint.AntennaFar, RigJoint.AntennaNear
        };
        /// <summary>At work and in a fall the head shows this share of the tilt the pose asks for (torso lean and nod together).</summary>
        private const float HeadTiltShare = 0.5f;
        /// <summary>The near feeler is the stiffer of the two: it turns this share of the far one's sway.</summary>
        private const float NearAntennaShare = 0.75f;

        public Transform Joint(RigJoint j)
        {
            return joints[(int)j];
        }

        private void Awake()
        {
            if (toolRenderer != null)
            {
                defaultTool = toolRenderer.sprite;
            }
            ComputeReach();
        }

        /// <summary>
        /// Reach of every joint, an upper bound that holds in any pose: its own sprite's farthest corner, or a child joint's
        /// rest offset plus that child's reach. Recomputed when the tool sprite changes.
        /// </summary>
        private void ComputeReach()
        {
            int n = (int)RigJoint.Count;
            if (joints == null || joints.Length < n)
            { return; }
            if (reach == null)
            {
                reach = new float[n];
                jointSprites = new SpriteRenderer[n];
                for (int j = 0; j < n; j++)
                {
                    jointSprites[j] = joints[j] != null ? joints[j].GetComponent<SpriteRenderer>() : null;
                }
            }
            for (int j = 0; j < n; j++)
            {
                reach[j] = 0f;
                SpriteRenderer sr = jointSprites[j];
                if (sr == null || sr.sprite == null)
                { continue; }
                Bounds b = sr.sprite.bounds;
                float x = Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x));
                float y = Mathf.Max(Mathf.Abs(b.min.y), Mathf.Abs(b.max.y));
                reach[j] = Mathf.Sqrt(x * x + y * y);
            }
            // Children first: a chain is at most a few joints long, so passing over all of them that often settles it.
            for (int pass = 0; pass < n; pass++)
            {
                bool changed = false;
                for (int c = 0; c < n; c++)
                {
                    Transform ct = joints[c];
                    if (ct == null)
                    { continue; }
                    for (int j = 0; j < n; j++)
                    {
                        if (j == c || joints[j] == null || ct.parent != joints[j])
                        { continue; }
                        Vector3 off = restPositions != null && restPositions.Length > c ? restPositions[c] : ct.localPosition;
                        float r = new Vector2(off.x, off.y).magnitude + reach[c];
                        if (r > reach[j] + 1e-5f)
                        {
                            reach[j] = r;
                            changed = true;
                        }
                    }
                }
                if (!changed)
                { break; }
            }
        }

        public void SetTool(Sprite toolSprite)
        {
            SetTool(toolSprite, ToolStyle.Pickaxe);
        }

        /// <summary>The sprite in the hand and the way it is used. A null sprite is the rig's own pickaxe.</summary>
        public void SetTool(Sprite toolSprite, ToolStyle style)
        {
            toolStyle = toolSprite != null ? style : ToolStyle.Pickaxe;
            ownTool = toolSprite == null;
            if (toolRenderer == null)
            { return; }
            toolRenderer.sprite = toolSprite != null ? toolSprite : defaultTool;
            if (toolOutline != null)
            {
                for (int i = 0; i < toolOutline.Length; i++)
                {
                    toolOutline[i].sprite = toolRenderer.sprite;
                }
            }
            ComputeReach();
        }

        /// <summary>
        /// A light outline around the whole figure, for the one character the player controls. Every body part gets eight
        /// flat-coloured copies of itself, pushed out a little in each direction and drawn behind the figure; they are
        /// children of the parts, so they follow every pose for free. Built once, on first use.
        /// </summary>
        /// <summary>
        /// Thickness (rig units) and colour of the outline, and how far out its dark edge reaches. Costs nothing when
        /// none of them changed.
        /// </summary>
        public void SetOutlineStyle(float rigUnits, Color color, float edgeUnits)
        {
            bool move = Mathf.Abs(rigUnits - outlineOffset) > 0.0002f || Mathf.Abs(edgeUnits - edgeOffset) > 0.0002f;
            bool tint = color != outlineColor;
            if (!move && !tint)
            { return; }
            outlineOffset = rigUnits;
            edgeOffset = edgeUnits;
            outlineColor = color;
            if (outlineCopies == null)
            { return; }
            for (int i = 0; i < outlineCopies.Length; i++)
            {
                SpriteRenderer copy = outlineCopies[i];
                if (copy == null)
                { continue; }
                bool edge = i % CopiesPerPart >= OutlineCopies;
                if (move)
                {
                    float r = edge ? edgeOffset : outlineOffset;
                    float angle = (i % OutlineCopies) * Mathf.PI * 2f / OutlineCopies;
                    copy.transform.localPosition = new Vector3(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r, 0f);
                }
                if (tint && !edge)
                {
                    copy.color = outlineColor;
                }
            }
        }

        /// <summary>Every part at this alpha (a rig that fades out where my miner left; critique round 3, C8).</summary>
        public void SetAlpha(float a)
        {
            if (renderers == null)
            { return; }
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer r = renderers[i];
                if (r == null)
                { continue; }
                Color c = r.color;
                c.a = a;
                r.color = c;
            }
        }

        /// <summary>The figure drawn as one flat white shape (arrival flash, C8), or back to its own lit colours.</summary>
        public void SetFlash(bool on)
        {
            if (on == flashing || renderers == null)
            { return; }
            Material m = on ? RenderMaterials.Silhouette : RenderMaterials.CharacterLit;
            if (m == null)
            { return; }
            flashing = on;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].sharedMaterial = m;
                }
            }
        }

        public void SetOutline(bool on)
        {
            if (on == outlineOn)
            { return; }
            outlineOn = on;
            if (on && outlineRoots == null)
            {
                BuildOutline();
            }
            if (outlineRoots == null)
            { return; }
            for (int i = 0; i < outlineRoots.Length; i++)
            {
                outlineRoots[i].gameObject.SetActive(on);
            }
        }

        /// <summary>The figures are drawn at three texels to the art pixel (Art/Characters): the line is one art pixel wide.</summary>
        private const float ArtPixelTexels = 3f;
        /// <summary>Eight neighbours: with the four sides only, the line breaks at every step of a slanted edge.</summary>
        private const int RingCopies = 8;
        private static readonly int[] RingDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] RingDy = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly Color RingColor = new Color(1f, 0.96f, 0.82f, 1f);
        private Transform[] ringRoots;
        private SpriteRenderer[] ringCopies;
        private bool ringOn;

        /// <summary>
        /// A bright line, one art pixel wide, around the parts of the figure that ground hides (my miner). The copies
        /// follow their part's sprite and visibility in TickCoverRing.
        /// </summary>
        public void SetCoverRing(bool on)
        {
            if (on == ringOn)
            { return; }
            ringOn = on;
            if (on && ringRoots == null)
            {
                BuildCoverRing();
            }
            if (ringRoots == null)
            { return; }
            for (int i = 0; i < ringRoots.Length; i++)
            {
                ringRoots[i].gameObject.SetActive(on);
            }
        }

        private void BuildCoverRing()
        {
            Material material = RenderMaterials.CoverRing;
            if (material == null || renderers == null)
            { return; }
            ringRoots = new Transform[renderers.Length];
            ringCopies = new SpriteRenderer[renderers.Length * RingCopies];
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer source = renderers[i];
                Transform root = new GameObject("CoverRing").transform;
                root.SetParent(source.transform, false);
                ringRoots[i] = root;
                // One pixel of the part's own art, in the part's own axes: it turns with the part.
                float px = source.sprite != null ? (dots != null ? 1f : ArtPixelTexels) / source.sprite.pixelsPerUnit : 0.03f;
                for (int k = 0; k < RingCopies; k++)
                {
                    GameObject go = new GameObject("Copy");
                    go.transform.SetParent(root, false);
                    // Only the soles sit on the ground. Other parts turn in their own axes.
                    bool boot = dots != null && (source.transform == Joint(RigJoint.NearBoot)
                        || source.transform == Joint(RigJoint.FarBoot));
                    int dy = boot ? Mathf.Max(0, RingDy[k]) : RingDy[k];
                    go.transform.localPosition = new Vector3(RingDx[k] * px, dy * px, 0f);
                    SpriteRenderer copy = go.AddComponent<SpriteRenderer>();
                    copy.sprite = source.sprite;
                    copy.sharedMaterial = material;
                    copy.color = RingColor;
                    copy.sortingOrder = RigSortOrder.CoverRing;
                    ringCopies[i * RingCopies + k] = copy;
                }
            }
        }

        /// <summary>Once a frame while the ring is on: each copy shows what its part shows.</summary>
        public void TickCoverRing()
        {
            if (!ringOn || ringCopies == null)
            { return; }
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer source = renderers[i];
                bool on = source.enabled && source.gameObject.activeInHierarchy;
                Sprite sprite = source.sprite;
                for (int k = 0; k < RingCopies; k++)
                {
                    SpriteRenderer copy = ringCopies[i * RingCopies + k];
                    if (copy.enabled != on)
                    {
                        copy.enabled = on;
                    }
                    if ((object)copy.sprite != (object)sprite)
                    {
                        copy.sprite = sprite;
                    }
                    if (copy.flipX != source.flipX)
                    {
                        copy.flipX = source.flipX;
                    }
                }
            }
        }

        private void BuildOutline()
        {
            Material material = RenderMaterials.Silhouette;
            if (material == null || renderers == null)
            { return; }
            outlineRoots = new Transform[renderers.Length];
            outlineCopies = new SpriteRenderer[renderers.Length * CopiesPerPart];
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer source = renderers[i];
                Transform root = new GameObject("Outline").transform;
                root.SetParent(source.transform, false);
                outlineRoots[i] = root;
                bool isTool = source == toolRenderer;
                if (isTool)
                {
                    toolOutline = new SpriteRenderer[CopiesPerPart];
                }
                for (int k = 0; k < CopiesPerPart; k++)
                {
                    bool edge = k >= OutlineCopies;
                    float r = edge ? edgeOffset : outlineOffset;
                    float angle = (k % OutlineCopies) * Mathf.PI * 2f / OutlineCopies;
                    GameObject go = new GameObject("Copy");
                    go.transform.SetParent(root, false);
                    go.transform.localPosition = new Vector3(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r, 0f);
                    SpriteRenderer copy = go.AddComponent<SpriteRenderer>();
                    copy.sprite = source.sprite;
                    copy.sharedMaterial = material;
                    copy.color = edge ? edgeColor : outlineColor;
                    outlineCopies[i * CopiesPerPart + k] = copy;
                    // Behind every part of the figure, the dark edge behind the coloured line (RigSortOrder).
                    copy.sortingOrder = edge ? RigSortOrder.OutlineEdge : RigSortOrder.Outline;
                    if (isTool)
                    {
                        toolOutline[k] = copy;
                    }
                }
            }
        }

        /// <summary>A pooled rig handed to another character starts from its first pose, without blending from the last owner's.</summary>
        /// <summary>The next pose is blended in from the one showing now, as on a change of state.</summary>
        public void RestartBlend()
        {
            if (!posed)
            { return; }
            System.Array.Copy(shown, from, ValueCount);
            System.Array.Copy(chShown, chFrom, RigClipLibrary.Channels);
            blend = 0f;
        }

        public void ResetPose()
        {
            posed = false;
            rotValid = false;
            posValid = false;
            heldValid = false;
            blend = 1f;
            landAge = 10f;
        }

        public static ToolStyle StyleOf(string toolId)
        {
            switch (toolId)
            {
                case "drill":
                    return ToolStyle.Drill;
                case "laser":
                    return ToolStyle.Laser;
                case "charge":
                    return ToolStyle.Charge;
                default:
                    return ToolStyle.Pickaxe;
            }
        }

        /// <summary>
        /// Every part back to its own colours. The overalls of the seven variants are painted in fixed palettes, so the
        /// worker's hue (still stored and saved) is not laid over them: a tint would break the palette.
        /// </summary>
        public void SetTint(float hueShift)
        {
            if (renderers == null)
            { return; }
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer r = renderers[i];
                if (r != null)
                {
                    r.color = Color.white;
                }
            }
            if (backShown)
            {
                // The colours were just set afresh: the back view is put on again.
                backShown = false;
                SetBack(true);
            }
        }

        /// <summary>How dark the head is drawn from behind: the eyes go with it, so no face shows.</summary>
        private const float BackHeadShade = 0.16f;
        /// <summary>Over every other part: from behind the pack is what is seen of the body.</summary>
        private const int BackPackOrder = RigSortOrder.BackpackFromBehind;
        private bool backShown;
        private bool backKnown;
        private SpriteRenderer backHead;
        private SpriteRenderer backPack;
        private int backPackOrder;
        private float backPackDx;
        /// <summary>By joint: the renderer whose picture is changed for the back view, and the picture it shows from the front.</summary>
        private SpriteRenderer[] backParts;
        private Sprite[] frontSprites;
        private bool backDrawn;
        /// <summary>Seen from behind the arms reach away from us, to the frame: they go behind the head, the body and the pack, and only what comes out past the head shows.</summary>
        private static readonly RigJoint[] Arms = { RigJoint.NearUpperArm, RigJoint.FarUpperArm, RigJoint.NearForearm, RigJoint.FarForearm, RigJoint.NearHand, RigJoint.FarHand };
        private static readonly int[] BackArmOrders =
        {
            RigSortOrder.BackArmUpper, RigSortOrder.BackArmUpper, RigSortOrder.BackArmFore, RigSortOrder.BackArmFore, RigSortOrder.BackArmHand, RigSortOrder.BackArmHand
        };
        private readonly SpriteRenderer[] armParts = new SpriteRenderer[6];
        private readonly int[] armOrders = new int[6];

        /// <summary>
        /// The figure seen from behind (on the climbing frame): head, helmet, torso, pack and far feeler show their back
        /// pictures, the pack sits in the middle of the back over the body, the arms reach behind it, the tool is
        /// put away. A rig without back pictures darkens its head instead and moves the pack it has.
        /// </summary>
        private void SetBack(bool on)
        {
            if (on == backShown || joints == null)
            { return; }
            backShown = on;
            if (!backKnown)
            {
                backKnown = true;
                int n = joints.Length;
                backParts = new SpriteRenderer[n];
                frontSprites = new Sprite[n];
                for (int j = 0; j < n; j++)
                {
                    if (backSprites == null || j >= backSprites.Length || backSprites[j] == null || joints[j] == null)
                    { continue; }
                    backParts[j] = joints[j].GetComponent<SpriteRenderer>();
                    if (backParts[j] != null)
                    {
                        frontSprites[j] = backParts[j].sprite;
                        backDrawn = true;
                    }
                }
                Transform head = joints[(int)RigJoint.Head];
                Transform pack = joints[(int)RigJoint.Backpack];
                Transform torso = joints[(int)RigJoint.Torso];
                backHead = head != null ? head.GetComponent<SpriteRenderer>() : null;
                backPack = pack != null ? pack.GetComponent<SpriteRenderer>() : null;
                SpriteRenderer body = torso != null ? torso.GetComponent<SpriteRenderer>() : null;
                if (backPack != null)
                {
                    backPackOrder = backPack.sortingOrder;
                    if (backParts[(int)RigJoint.Backpack] != null)
                    {
                        // The back picture of the pack has its pivot in its middle: it goes on the torso's own axis.
                        backPackDx = -Rest(RigJoint.Backpack).x;
                    }
                    else if (body != null && pack.parent != null)
                    {
                        // How far the pack is from the middle of the torso, in the space the pack is moved in.
                        backPackDx = pack.parent.InverseTransformPoint(body.bounds.center).x - pack.parent.InverseTransformPoint(backPack.bounds.center).x;
                    }
                }
                for (int i = 0; dots == null && i < Arms.Length; i++)
                {
                    Transform arm = joints[(int)Arms[i]];
                    armParts[i] = arm != null ? arm.GetComponent<SpriteRenderer>() : null;
                    armOrders[i] = armParts[i] != null ? armParts[i].sortingOrder : 0;
                }
            }
            for (int j = 0; j < backParts.Length; j++)
            {
                if (backParts[j] != null)
                {
                    backParts[j].sprite = on ? backSprites[j] : frontSprites[j];
                }
            }
            if (backDrawn)
            {
                for (int i = 0; dots == null && i < Arms.Length; i++)
                {
                    if (armParts[i] != null)
                    {
                        armParts[i].sortingOrder = on ? BackArmOrders[i] : armOrders[i];
                    }
                }
                if (outlineCopies != null && renderers != null)
                {
                    // The outline is made of copies of the parts: they follow the change of picture.
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        for (int k = 0; k < CopiesPerPart; k++)
                        {
                            SpriteRenderer copy = outlineCopies[i * CopiesPerPart + k];
                            if (copy != null && renderers[i] != null)
                            {
                                copy.sprite = renderers[i].sprite;
                            }
                        }
                    }
                }
            }
            else if (backHead != null)
            {
                float shade = on ? BackHeadShade : 1f;
                backHead.color = new Color(shade, shade, shade, backHead.color.a);
            }
            if (dots == null && backPack != null)
            {
                backPack.sortingOrder = on ? BackPackOrder : backPackOrder;
            }
            ShowTool(!on && !toolHidden);
            heldValid = false;
        }

        private void ShowTool(bool on)
        {
            if (toolRenderer == null)
            { return; }
            toolRenderer.enabled = on;
            if (toolOutline != null)
            {
                for (int i = 0; i < toolOutline.Length; i++)
                {
                    toolOutline[i].enabled = on;
                }
            }
        }

        public void SetSortingOrder(int order)
        {
            if (sortingGroup != null)
            {
                sortingGroup.sortingOrder = order;
            }
        }

        private void Rot(RigJoint j, float degrees)
        {
            int i = (int)j;
            // A prefab built before a joint was added has a shorter list.
            Transform t = i < joints.Length ? joints[i] : null;
            if (t == null)
            { return; }
            if (rotValid && degrees == rotShown[i])
            { return; }
            rotShown[i] = degrees;
            t.localRotation = Quaternion.Euler(0f, 0f, degrees);
        }

        private void Offset(RigJoint j, float dx, float dy)
        {
            Transform t = joints[(int)j];
            if (t == null || restPositions == null)
            { return; }
            Vector3 r = restPositions[(int)j];
            t.localPosition = new Vector3(r.x + dx, r.y + dy, r.z);
        }

        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Arrives a little past the end and settles back: anticipation and follow-through.</summary>
        private static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t) - 1f;
            return 1f + 2.4f * t * t * t + 1.4f * t * t;
        }

        /// <summary>One bump: 0 at both ends, 1 in the middle of the span.</summary>
        private static float Bump(float t, float span)
        {
            return Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / span));
        }

        /// <summary>
        /// Grip (sprite pivot) to striking tip of the rig pickaxe, in tool-local meters (108x93 px, pivot 24,27 px from the
        /// bottom left; the lower point of the blade is the art dot 23 right and 3 up of the grip, 3 px to a dot).
        /// </summary>
        public static readonly Vector2 ToolTip = new Vector2(0.705f, 0.09f);
        /// <summary>
        /// Grip to tip of the tool pictures drawn for the older pickaxe's grip (the shovel: 92x96 px, pivot 18,28 px from
        /// the bottom left, point at 87,61 px).
        /// </summary>
        public static readonly Vector2 DrawnToolTip = new Vector2(0.69f, 0.33f);
        /// <summary>Grip to working end of the drawn tools (Tools/CharacterArt/make_tools.js prints these).</summary>
        private static readonly Vector2 DrillTip = new Vector2(0.44f, 0.16f);
        private static readonly Vector2 LaserTip = new Vector2(0.48f, 0.12f);
        private static readonly Vector2 ChargeTip = new Vector2(0f, -0.14f);

        /// <summary>Grip to working end of a tool, in tool-local meters.</summary>
        public static Vector2 TipOf(ToolStyle style)
        {
            switch (style)
            {
                case ToolStyle.Drill:
                case ToolStyle.PowerDrill:
                    return DrillTip;
                case ToolStyle.Laser:
                    return LaserTip;
                case ToolStyle.Charge:
                    return ChargeTip;
                case ToolStyle.Shovel:
                    return DrawnToolTip;
                default:
                    return ToolTip;
            }
        }

        /// <summary>Grip to tip of what is swung now: the rig's own pickaxe, or a tool picture on the older grip.</summary>
        public Vector2 SwingTip
        {
            get { return ownTool ? ToolTip : DrawnToolTip; }
        }

        /// <summary>Grip to the point where the far hand supports the tool (tool-local meters).</summary>
        private Vector2 FarGripOf(ToolStyle style)
        {
            switch (style)
            {
                case ToolStyle.Drill:
                    return new Vector2(0.12f, 0.02f);
                case ToolStyle.PowerDrill:
                    // The carrying handle on top of the body.
                    return new Vector2(0.03f, 0.3f);
                case ToolStyle.Shovel:
                    // Well down the shaft toward the blade: the hand that lifts the load.
                    return new Vector2(0.27f, 0.13f);
                case ToolStyle.Laser:
                    return new Vector2(0.2f, 0f);
                case ToolStyle.Charge:
                    return new Vector2(-0.12f, 0f);
                default:
                    // Down the handle from the grip: three art dots on the rig's own pickaxe.
                    return ownTool ? new Vector2(-0.09f, -0.09f) : new Vector2(-0.05f, -0.1f);
            }
        }

        /// <summary>The rig's own pickaxe is carried lowered this far (degrees): upright, its head stood in front of the near eye.</summary>
        public const float PickaxeCarry = -20f;

        public const float ShovelCarry = -75f;
        /// <summary>The raised hand of a wind-up (upper arm, forearm; degrees): as high as it goes without crossing the face.</summary>
        private const float RaiseArm = 92f;
        private const float RaiseFore = 6f;

        /// <summary>How the tool hangs from the hand when it is only carried (degrees).</summary>
        private float CarryAngle(ToolStyle style)
        {
            if (ownTool)
            { return PickaxeCarry; }
            switch (style)
            {
                case ToolStyle.Drill:
                    return -6f;
                case ToolStyle.PowerDrill:
                    return -12f;
                case ToolStyle.Laser:
                    return -8f;
                case ToolStyle.Shovel:
                    // Blade down ahead of the boots (key pose 1), clear of the ground through a walk.
                    return ShovelCarry;
                default:
                    return 0f;
            }
        }

        private static float Deg(Vector2 v)
        {
            return Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        }

        private static Vector2 Dir(float deg)
        {
            float r = deg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(r), Mathf.Sin(r));
        }

        private Vector2 Rest(RigJoint j)
        {
            if (restPositions == null || restPositions.Length <= (int)j)
            { return Vector2.zero; }
            return restPositions[(int)j];
        }

        /// <summary>Shoulder position in facing-local meters (x forward, y up from the feet) for a torso lean in degrees.</summary>
        private Vector2 ShoulderAt(RigJoint upperArm, float lean, float pelvisDy)
        {
            Vector2 pelvis = Rest(RigJoint.Pelvis) + new Vector2(0f, pelvisDy);
            return pelvis + Rotate(Rest(upperArm), -lean);
        }

        private static Vector2 Rotate(Vector2 v, float deg)
        {
            float r = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(r);
            float s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private float ArmLength()
        {
            return (Rest(RigJoint.NearForearm) + Rest(RigJoint.NearHand)).magnitude;
        }

        /// <summary>
        /// Two-link reach: a straight near arm (shoulder to hand) plus the tool (grip to tip) so that the tool tip lands on the
        /// target. Of the two solutions it takes the one with the hands forward and the tool continuing the arm, as at the end
        /// of an overhead swing. Returns the near upper-arm rotation (with a straight elbow) and the tool rotation relative
        /// to the hand. The short arm of the two-head rig reaches only a ring around the shoulder: for a target inside or
        /// outside it, shift is how far the whole body has to move so the tip still lands.
        /// </summary>
        private void SolveStrike(Vector2 target, float lean, Vector2 tip, out float upperArm, out float toolRot, out Vector2 shift)
        {
            Vector2 shoulder = ShoulderAt(RigJoint.NearUpperArm, lean, 0f);
            Vector2 armVec = Rest(RigJoint.NearForearm) + Rest(RigJoint.NearHand);
            float armLen = armVec.magnitude;
            float armBase = Deg(armVec);
            float toolLen = tip.magnitude;
            float toolBase = Deg(tip);
            Vector2 toTarget = target - shoulder;
            float d = toTarget.magnitude;
            float dr = Mathf.Clamp(d, Mathf.Abs(armLen - toolLen) + 1e-4f, armLen + toolLen - 1e-4f);
            Vector2 dirTo = d < 1e-4f ? Vector2.right : toTarget / d;
            float inner = Mathf.Abs(armLen - toolLen) + 1e-4f;
            if (d < inner)
            {
                // Too close for the tool: step straight back along the floor rather than lifting the boots off it.
                dirTo = new Vector2(Mathf.Sqrt(inner * inner - toTarget.y * toTarget.y), toTarget.y) / inner;
            }
            Vector2 solved = shoulder + dirTo * dr;
            shift = target - solved;
            float cosA = (armLen * armLen + dr * dr - toolLen * toolLen) / (2f * armLen * dr);
            float armDeg = Deg(dirTo) + Mathf.Acos(Mathf.Clamp(cosA, -1f, 1f)) * Mathf.Rad2Deg;
            Vector2 hand = shoulder + Dir(armDeg) * armLen;
            float tipDeg = Deg(solved - hand);
            // World arm angle = -lean + upperArm + armBase; world tip angle = -lean + upperArm + forearm(0) + tool + toolBase.
            // Wrapped, so a blend from or to the carry pose always goes the short way round.
            upperArm = Mathf.DeltaAngle(0f, armDeg + lean - armBase);
            toolRot = Mathf.DeltaAngle(0f, tipDeg + lean - upperArm - toolBase);
        }

        /// <summary>Far arm (upper arm + forearm) reaching for its place on the tool, elbow bent downward.</summary>
        private void SolveFarArm(float lean, float nearUpper, float nearFore, float toolRot, Vector2 farGrip, out float upper, out float fore)
        {
            Vector2 nearShoulder = ShoulderAt(RigJoint.NearUpperArm, lean, 0f);
            float upperWorld = -lean + nearUpper;
            Vector2 elbow = nearShoulder + Rotate(Rest(RigJoint.NearForearm), upperWorld);
            Vector2 hand = elbow + Rotate(Rest(RigJoint.NearHand), upperWorld + nearFore);
            Vector2 grip = hand + Rotate(farGrip, upperWorld + nearFore + toolRot);
            Vector2 shoulder = ShoulderAt(RigJoint.FarUpperArm, lean, 0f);
            Vector2 seg1 = Rest(RigJoint.FarForearm);
            Vector2 seg2 = Rest(RigJoint.FarHand);
            float l1 = seg1.magnitude;
            float l2 = seg2.magnitude;
            Vector2 to = grip - shoulder;
            float d = to.magnitude;
            float toDeg = Deg(to);
            float a1;
            float a2;
            if (d >= l1 + l2 - 1e-4f || d < 1e-4f)
            {
                a1 = toDeg;
                a2 = toDeg;
            }
            else
            {
                float dc = Mathf.Max(d, Mathf.Abs(l1 - l2) + 1e-4f);
                float cosA = (l1 * l1 + dc * dc - l2 * l2) / (2f * l1 * dc);
                a1 = toDeg - Mathf.Acos(Mathf.Clamp(cosA, -1f, 1f)) * Mathf.Rad2Deg;
                a2 = Deg(grip - (shoulder + Dir(a1) * l1));
            }
            // World upper angle = -lean + upper + base1; world forearm angle = -lean + upper + fore + base2.
            upper = Mathf.DeltaAngle(0f, a1 + lean - Deg(seg1));
            fore = Mathf.DeltaAngle(0f, a2 + lean - upper - Deg(seg2));
        }

        /// <summary>
        /// Poses the skeleton. cycle = distance-driven gait phase (so footsteps scale with real speed), time = seconds this
        /// rig has been shown, swing = 0..1 progress of one use of the tool with its effect at impactAt, strike = centre of
        /// the struck cell in facing-local meters from the feet (x forward, y up). With the pickaxe and the drill the tool
        /// tip is on that point at impact.
        /// </summary>
        public void Pose(AnimState state, int facing, float cycle, float time, float swing, float impactAt, Vector2 strike)
        {
            if (PixelCapture.RestPose)
            {
                HoldRest(facing);
                dots?.Update(AnimState.Idle, 0, false);
                return;
            }
            if (PixelCapture.IdlePose)
            {
                state = AnimState.Idle;
            }
            SetBack(state == AnimState.Ladder);
            if (toolHidden != (state == AnimState.Throw))
            {
                // Both hands are busy with the stick: the tool is put away for the throw.
                toolHidden = state == AnimState.Throw;
                ShowTool(!backShown && !toolHidden);
            }
            float dt = time - lastTime;
            lastTime = time;
            bool snap = !posed || dt < 0f || dt > 0.5f;
            if (snap)
            {
                dt = 0f;
                heldValid = false;
            }
            if (!posed || state != lastState)
            {
                if (!snap)
                {
                    System.Array.Copy(shown, from, ValueCount);
                    System.Array.Copy(chShown, chFrom, RigClipLibrary.Channels);
                    blend = 0f;
                    if (lastState == AnimState.Fall)
                    {
                        // Feet just touched down: the figure squashes and springs back.
                        landAge = 0f;
                    }
                }
                lastState = state;
            }
            posed = true;

            clipPose = false;
            if (BakeProcedural)
            {
                PoseProcedural(state, cycle, time, swing, impactAt, strike, dt, snap);
            }
            else
            {
                PoseFromClips(state, cycle, time, swing, impactAt, strike, dt, snap);
            }
            // The art has a texel grid. The bones are continuous even at the smallest zoom.
            bool onGrid = dots == null && OnPixelGrid && PoseOnPixels && RigPixels > 0.0 && BodyPixels >= 1.0;
            if (dots == null && !onGrid)
            {
                if (SquashInPixelSteps && BodyPixels >= 1.0)
                {
                    pose[0] = (float)(System.Math.Round(pose[0] * BodyPixels) / BodyPixels);
                }
                pose[1] = OnArtTexels(pose[1]);
                pose[2] = OnArtTexels(pose[2]);
                pose[3] = OnArtTexels(pose[3]);
                pose[4] = OnArtTexels(pose[4]);
                if (clipPose)
                {
                    for (int k = 0; k < JointValues; k += 3)
                    {
                        jointPose[k] = OnArtTexels(jointPose[k]);
                        jointPose[k + 1] = OnArtTexels(jointPose[k + 1]);
                    }
                }
                heldValid = false;
            }
            if (BakeProcedural)
            {
                scaleShown = 1f - pose[0] * 0.6f;
            }
            if (clipPose)
            {
                if (!onGrid || !ClipPoseHeld(facing))
                {
                    ShowClipPose(facing);
                }
            }
            else if (!onGrid || !PoseHeld(facing))
            {
                ShowPose(facing);
            }
            if (dots != null)
            {
                // The upward clip has no depth key. Tuck the whole grip behind the face
                // on both wind-ups and bring the shaft and glove forward together at contact.
                bool working = state == AnimState.Mine || state == AnimState.Build;
                dots.Update(state, time, working && (behindWanted || swing < impactAt));
                return;
            }
            // Hauled back over the shoulder, the pickaxe passes behind the head instead of across the face.
            bool behind = behindWanted;
            if (toolRenderer != null && behind != toolBehind)
            {
                if (!toolOrderKnown)
                {
                    toolOrder = toolRenderer.sortingOrder;
                    toolOrderKnown = true;
                }
                toolBehind = behind;
                toolRenderer.sortingOrder = behind ? RigSortOrder.ToolBehindHead : toolOrder;
            }
        }

        /// <summary>
        /// Editor only (CharacterClipBaker): the old hand-written poses, kept until the clips made from them are checked.
        /// The game plays the clips (PoseFromClips).
        /// </summary>
        public static bool BakeProcedural;
        private bool behindWanted;
        private float scaleShown = 1f;

        private void PoseProcedural(AnimState state, float cycle, float time, float swing, float impactAt, Vector2 strike, float dt, bool snap)
        {
            float carry = CarryAngle(toolStyle);
            for (int i = 0; i < ValueCount; i++)
            {
                want[i] = 0f;
            }
            toolOverShoulder = false;
            want[NearUpper] = 4f;
            want[NearFore] = 8f;
            want[FarUpper] = -4f;
            want[FarFore] = 8f;
            want[Tool] = carry;
            float phase = cycle * Mathf.PI * 2f;
            float s = Mathf.Sin(phase);
            float c = Mathf.Cos(phase);
            float breathe = Mathf.Sin(time * 2.2f);
            switch (state)
            {
                case AnimState.Walk:
                {
                    // A waddle: the legs are short, so the whole figure does the walking. It is highest (and stretched) as
                    // the legs pass, lowest (and squashed) as a boot lands. Head, helmet, backpack and tool follow late.
                    float up = c * c;
                    // The legs are six art dots long: they swing wide and step often, or the feet would not be seen to move.
                    want[NearThigh] = 26f * s;
                    want[FarThigh] = -26f * s;
                    want[NearShin] = -Mathf.Max(0f, -s) * 30f - 2f;
                    want[FarShin] = -Mathf.Max(0f, s) * 30f - 2f;
                    want[NearUpper] = -22f * Mathf.Sin(phase - 0.35f);
                    want[FarUpper] = 22f * Mathf.Sin(phase - 0.35f);
                    want[NearFore] = 10f + 6f * Mathf.Max(0f, s);
                    want[FarFore] = 10f + 6f * Mathf.Max(0f, -s);
                    want[PY] = up * 0.04f - 0.014f;
                    want[Squash] = (up - 0.5f) * 0.08f;
                    want[Lean] = 3f + 1.5f * s;
                    want[Head] = 2.8f * Mathf.Sin(phase * 2f - 0.9f);
                    want[Pack] = -0.016f * Mathf.Sin(phase * 2f - 1.3f);
                    want[HelmetDy] = 0.01f * Mathf.Sin(phase * 2f - 1.7f);
                    want[Tool] = carry + 10f * Mathf.Sin(phase - 0.7f);
                    want[Antenna] = 6f * Mathf.Sin(phase * 2f - 2.1f);
                    break;
                }
                case AnimState.Climb:
                {
                    // Hand over hand; the tool is kept upright beside the helmet, not across the face.
                    float pull = c * c;
                    want[NearUpper] = 112f + 22f * s;
                    want[FarUpper] = 112f - 22f * s;
                    want[NearFore] = -14f + 8f * s;
                    want[FarFore] = -14f - 8f * s;
                    want[NearThigh] = 22f + 20f * s;
                    want[FarThigh] = 22f - 20f * s;
                    want[NearShin] = -28f;
                    want[FarShin] = -28f;
                    want[Lean] = 3f;
                    want[PY] = pull * 0.02f;
                    want[Squash] = (pull - 0.5f) * 0.05f;
                    want[Head] = -3f + 2f * Mathf.Sin(phase * 2f - 0.8f);
                    want[Pack] = -0.012f * Mathf.Sin(phase * 2f - 1.2f);
                    want[Tool] = 24f - want[NearUpper] - want[NearFore];
                    want[Antenna] = 3f * Mathf.Sin(phase * 2f - 1.6f);
                    break;
                }
                case AnimState.Ladder:
                {
                    // Seen from behind, on the frame: the arms reach up to either side, the knees turn out. A hand and
                    // the opposite boot go up together and hold, then the other pair; the holds are long and the changes
                    // quick, so it reads as steps and not as a swing.
                    float h = s / Mathf.Sqrt(s * s + 0.12f);
                    float change = 1f - h * h;
                    // Up and out past either side of the head, which hides most of the arm: the hands come out beside it, on the
                    // frame (the far arm turns the other way round to get there).
                    want[NearUpper] = 101f + 12f * h;
                    want[FarUpper] = -93f + 12f * h;
                    want[NearFore] = 16f - 8f * h;
                    want[FarFore] = -16f - 8f * h;
                    want[NearThigh] = 18f - 14f * h;
                    want[FarThigh] = -18f - 14f * h;
                    want[NearShin] = -1.5f * want[NearThigh];
                    want[FarShin] = -1.5f * want[FarThigh];
                    want[Lean] = 0f;
                    want[PY] = change * 0.022f;
                    want[Squash] = (change - 0.5f) * 0.04f;
                    want[Head] = 1.5f * h;
                    want[Pack] = -0.012f * Mathf.Sin(phase * 2f - 1.2f);
                    want[Tool] = 0f;
                    // From the climb's own phase only: hanging still, they are still.
                    want[Antenna] = 3f * h;
                    break;
                }
                case AnimState.Fall:
                {
                    // Stretched long, limbs flailing, loose things floating up.
                    float flail = Mathf.Sin(time * 15f);
                    want[NearUpper] = 82f + 16f * flail;
                    want[FarUpper] = 98f - 16f * flail;
                    want[NearFore] = 12f;
                    want[FarFore] = 12f;
                    want[NearThigh] = 16f + 8f * flail;
                    want[FarThigh] = -16f - 8f * flail;
                    want[NearShin] = -18f;
                    want[FarShin] = -12f;
                    want[Head] = -5f;
                    want[Squash] = 0.07f;
                    want[Pack] = 0.03f;
                    want[HelmetDy] = 0.015f;
                    want[Tool] = 30f - want[NearUpper] - want[NearFore];
                    want[Antenna] = 9f + 3f * flail;
                    break;
                }
                case AnimState.Build:
                    // Construction: the pickaxe swing toward the site at 0.6 times the pace (no terrain change).
                    MinePickaxe(swing, impactAt, strike);
                    want[Antenna] = WorkAntenna();
                    break;
                case AnimState.Mine:
                    switch (toolStyle)
                    {
                        case ToolStyle.Drill:
                            MineDrill(time, swing, impactAt, strike, carry, 0f);
                            break;
                        case ToolStyle.PowerDrill:
                            MineDrill(time, swing, impactAt, strike, carry, 1f);
                            break;
                        case ToolStyle.Shovel:
                            MineShovel(swing, impactAt, strike);
                            break;
                        case ToolStyle.Laser:
                            MineLaser(time, swing, impactAt, strike, carry);
                            break;
                        case ToolStyle.Charge:
                            MineCharge(swing, impactAt, strike, carry);
                            break;
                        default:
                            MinePickaxe(swing, impactAt, strike);
                            break;
                    }
                    want[Antenna] = WorkAntenna();
                    break;
                case AnimState.Throw:
                    PoseThrow(swing, strike);
                    want[Antenna] = WorkAntenna();
                    break;
                case AnimState.Unload:
                    // Handing the load over: a small bow that bobs, both hands forward, the tool lowered.
                    want[Lean] = 6f + breathe * 1.5f;
                    want[NearUpper] = 38f;
                    want[FarUpper] = 30f;
                    want[NearFore] = 20f;
                    want[FarFore] = 20f;
                    want[PY] = -0.012f + breathe * 0.006f;
                    want[Squash] = -0.02f + breathe * 0.015f;
                    want[Head] = 3f;
                    want[Pack] = 0.006f * breathe;
                    want[Tool] = carry - 30f;
                    want[Antenna] = 2f * Mathf.Sin(time * 2.2f - 1.5f);
                    break;
                case AnimState.Ride:
                    // Standing on a moving platform: a slow sway.
                    want[NearUpper] = 6f + breathe * 2f;
                    want[FarUpper] = -2f;
                    want[PY] = breathe * 0.003f;
                    want[Lean] = 1.2f * Mathf.Sin(time * 1.3f);
                    want[Squash] = 0.008f * breathe;
                    want[Head] = 1.2f * Mathf.Sin(time * 1.3f - 0.8f);
                    want[Antenna] = 1.5f * Mathf.Sin(time * 1.3f - 1.6f);
                    break;
                default:
                    // Idle: breathing shown as a slow squash and stretch, the head a beat behind.
                    want[NearUpper] = 4f + breathe * 2f;
                    want[FarUpper] = -4f - breathe * 2f;
                    want[PY] = breathe * 0.006f;
                    want[Squash] = 0.014f * breathe;
                    want[Head] = 1.5f * Mathf.Sin(time * 2.2f - 0.7f);
                    want[Pack] = -0.004f * Mathf.Sin(time * 2.2f - 0.9f);
                    want[Tool] = carry + 1.5f * Mathf.Sin(time * 2.2f - 1.1f);
                    want[Antenna] = 2.5f * Mathf.Sin(time * 2.2f - 1.5f);
                    break;
            }

            // Blend from the pose that was showing. A swing must be on its own pose well before the impact.
            blend = snap ? 1f : Mathf.Min(1f, blend + dt / BlendSeconds);
            if ((state == AnimState.Mine || state == AnimState.Build) && swing >= impactAt * 0.5f)
            {
                blend = 1f;
            }
            if (state == AnimState.Throw && swing >= ThrowWind * 0.2f)
            {
                blend = 1f;
            }
            float k = Ease(blend);
            for (int i = 0; i < ValueCount; i++)
            {
                shown[i] = blend >= 1f ? want[i] : from[i] + (want[i] - from[i]) * k;
            }
            landAge += dt;
            float squash = shown[Squash];
            if (landAge < 0.6f && state != AnimState.Mine && state != AnimState.Build && state != AnimState.Fall)
            {
                squash -= 0.14f * Mathf.Exp(-7f * landAge) * Mathf.Cos(16f * landAge);
            }
            pose[0] = squash;
            pose[1] = shown[PX];
            pose[2] = shown[PY];
            pose[3] = shown[Pack];
            pose[4] = shown[HelmetDy];
            // Hips below their rest height mean bent knees, not boots under the floor.
            // (Applied at the joints only: shown[] stays the plain pose that the next blend starts from.)
            bool hanging = state == AnimState.Climb || state == AnimState.Ladder || state == AnimState.Fall;
            float knee = hanging ? 0f : KneeBend(-pose[2]);
            pose[FirstTurn] = -shown[Lean];
            // The head is two thirds of the figure and drawn dot by dot: a few degrees of tilt break every edge of it into
            // steps. Standing, walking and climbing it stays upright (it turns back against the torso's lean); at work and
            // in a fall it keeps a share of the tilt, which is what shows the effort.
            bool tilts = state == AnimState.Mine || state == AnimState.Build || state == AnimState.Fall || state == AnimState.Throw;
            pose[FirstTurn + 1] = tilts ? shown[Lean] + HeadTiltShare * (shown[Head] - shown[Lean]) : shown[Lean];
            pose[FirstTurn + 2] = shown[NearUpper];
            pose[FirstTurn + 3] = shown[NearFore];
            pose[FirstTurn + 4] = shown[FarUpper];
            pose[FirstTurn + 5] = shown[FarFore];
            pose[FirstTurn + 6] = shown[NearThigh] + knee;
            pose[FirstTurn + 7] = shown[NearShin] - 2f * knee;
            pose[FirstTurn + 8] = shown[FarThigh] + knee;
            pose[FirstTurn + 9] = shown[FarShin] - 2f * knee;
            pose[FirstTurn + 10] = shown[Tool];
            pose[FirstTurn + 11] = BootTurn(RigJoint.NearBoot, pose[FirstTurn + 6], pose[FirstTurn + 7], pose[2], state);
            pose[FirstTurn + 12] = BootTurn(RigJoint.FarBoot, pose[FirstTurn + 8], pose[FirstTurn + 9], pose[2], state);
            pose[FirstTurn + 13] = shown[Antenna];
            pose[FirstTurn + 14] = shown[Antenna] * NearAntennaShare;
            behindWanted = (state == AnimState.Mine || state == AnimState.Build) && toolOverShoulder;
        }

        private readonly float[] chWant = new float[RigClipLibrary.Channels];
        private readonly float[] chShown = new float[RigClipLibrary.Channels];
        private readonly float[] chFrom = new float[RigClipLibrary.Channels];
        private readonly float[] chB = new float[RigClipLibrary.Channels];

        /// <summary>The clip set for the tool in hand (RigClipLibrary style keys).</summary>
        private int ClipStyle()
        {
            if (ownTool)
            { return RigClipLibrary.StyleOwnPickaxe; }
            switch (toolStyle)
            {
                case ToolStyle.Drill:
                    return RigClipLibrary.StyleDrill;
                case ToolStyle.PowerDrill:
                    return RigClipLibrary.StylePowerDrill;
                case ToolStyle.Laser:
                    return RigClipLibrary.StyleLaser;
                case ToolStyle.Charge:
                    return RigClipLibrary.StyleCharge;
                case ToolStyle.Shovel:
                    return RigClipLibrary.StyleShovel;
                default:
                    return RigClipLibrary.StyleDrawnPickaxe;
            }
        }

        /// <summary>
        /// This frame's pose from the character clips (Art/CharacterClips, shared by every character). A change of state
        /// blends in over BlendSeconds.
        /// </summary>
        private void PoseFromClips(AnimState state, float cycle, float time, float swing, float impactAt, Vector2 strike, float dt, bool snap)
        {
            RigClipLibrary lib = RigClipLibrary.Instance;
            List<RigClipLibrary.Entry> list = lib != null ? lib.Find((int)state, ClipStyle()) : null;
            if (list == null && lib != null)
            {
                list = lib.Find((int)state, RigClipLibrary.StyleOwnPickaxe);
            }
            if (list == null && lib != null)
            {
                list = lib.Find((int)AnimState.Idle, RigClipLibrary.StyleOwnPickaxe);
            }
            if (list == null || list.Count == 0)
            { return; }
            // Work and throw: the clip for above the front or the one for below it, whichever is nearer. No mixing.
            RigClipLibrary.Entry e = list[0];
            if (list.Count > 1)
            {
                Vector2 aim = state == AnimState.Throw ? strike.normalized : strike;
                float best = float.MaxValue;
                for (int i = 0; i < list.Count; i++)
                {
                    float d = (list[i].target - aim).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        e = list[i];
                    }
                }
            }
            System.Array.Clear(chWant, 0, chWant.Length);
            int[] active = lib.Active;
            jointMoves = lib.JointMoves;
            RigClipLibrary.SampleAdd(e, ClipTime(state, e, cycle, time, swing), 1f, chWant, active);
            if (ownTool)
            {
                // The pick sprite's pivot is the grip. Old clips also offset the picture
                // from the hand, which would let a rigid handle slide through the glove.
                int grip = RigClipLibrary.ChX(RigJoint.Pickaxe);
                chWant[grip] = chWant[grip + 1] = 0f;
                if (state == AnimState.Mine && e.hasTarget && e.target.y > .55f)
                    AimRaisedPick(e, active, swing, impactAt, strike);
            }
            if (e.state != (int)AnimState.Mine && e.state != (int)AnimState.Build && e.style == RigClipLibrary.StyleOwnPickaxe && !ownTool)
            {
                // Standing and walking clips hold the rig's own pickaxe: another tool is held at its own carry angle.
                chWant[RigClipLibrary.ChTurn(RigJoint.Pickaxe)] += CarryAngle(toolStyle) - PickaxeCarry;
            }
            blend = snap ? 1f : Mathf.Min(1f, blend + dt / BlendSeconds);
            if ((state == AnimState.Mine || state == AnimState.Build) && swing >= impactAt * 0.5f)
            {
                blend = 1f;
            }
            if (state == AnimState.Throw && swing >= ThrowWind * 0.2f)
            {
                blend = 1f;
            }
            float k = Ease(blend);
            for (int i = 0; i < active.Length; i++)
            {
                int c = active[i];
                if (blend >= 1f)
                {
                    chShown[c] = chWant[c];
                }
                else if (RigClipLibrary.IsTurn(c))
                {
                    chShown[c] = chFrom[c] + Mathf.DeltaAngle(chFrom[c], chWant[c]) * k;
                }
                else
                {
                    chShown[c] = chFrom[c] + (chWant[c] - chFrom[c]) * k;
                }
            }
            landAge += dt;
            float sx = chShown[RigClipLibrary.ChScaleX];
            float sy = chShown[RigClipLibrary.ChScaleY];
            if (state != AnimState.Mine && state != AnimState.Build && state != AnimState.Fall)
            {
                List<RigClipLibrary.Entry> land = lib.Find(RigClipLibrary.StateLand, RigClipLibrary.StyleAny);
                if (land != null && land.Count > 0 && landAge < land[0].length)
                {
                    // The landing clip adds its squash over whatever is played.
                    System.Array.Clear(chB, 0, chB.Length);
                    RigClipLibrary.SampleAdd(land[0], landAge / land[0].length, 1f, chB, active);
                    sx += chB[RigClipLibrary.ChScaleX] - 1f;
                    sy += chB[RigClipLibrary.ChScaleY] - 1f;
                }
            }
            scaleShown = sx;
            pose[0] = sy - 1f;
            // Every joint's offset and turn as the clip has it; parts no clip moves stay at rest.
            System.Array.Copy(chShown, RigClipLibrary.ChJoints, jointPose, 0, JointValues);
            clipPose = true;
            behindWanted = chShown[RigClipLibrary.ChToolBehind] > 0.5f;
        }

        // Apply a smooth angular correction around impact. Solve from the authored
        // contact pose, not each moving frame, so the wind-up keeps its original arc.
        private void AimRaisedPick(RigClipLibrary.Entry clip, int[] active, float swing, float impact, Vector2 target)
        {
            float weight = Ease(Mathf.InverseLerp(impact - .16f, impact, swing))
                         * Ease(Mathf.InverseLerp(impact + .37f, impact + .09f, swing));
            if (weight <= 0f) return;
            System.Array.Clear(chB, 0, chB.Length);
            RigClipLibrary.SampleAdd(clip, impact, 1f, chB, active);
            Vector2 Position(RigJoint joint)
            {
                int i = RigClipLibrary.ChX(joint);
                return Rest(joint) + new Vector2(chB[i], chB[i + 1]);
            }
            float Turn(RigJoint joint) => chB[RigClipLibrary.ChTurn(joint)];
            float hip = Turn(RigJoint.Pelvis), torso = hip + Turn(RigJoint.Torso);
            Vector2 shoulder = Position(RigJoint.Pelvis) + Rotate(Position(RigJoint.Torso), hip)
                + Rotate(Position(RigJoint.NearUpperArm), torso);
            Vector2 goal = new Vector2(target.x / chB[RigClipLibrary.ChScaleX],
                target.y / chB[RigClipLibrary.ChScaleY]) - shoulder;
            float fore = Turn(RigJoint.NearForearm);
            Vector2 arm = Position(RigJoint.NearForearm) + Rotate(Position(RigJoint.NearHand), fore);
            float a = arm.magnitude, b = ToolTip.magnitude;
            if (a < .0001f || goal.sqrMagnitude < 1e-8f) return;
            float d = Mathf.Clamp(goal.magnitude, Mathf.Abs(a - b) + .0001f, a + b - .0001f);
            float cos = (a * a + d * d - b * b) / (2f * a * d);
            float aim = Deg(goal) - Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * Mathf.Rad2Deg;
            float turn = torso + Turn(RigJoint.NearUpperArm);
            float upperDelta = Mathf.DeltaAngle(turn + Deg(arm), aim);
            float wrist = turn + upperDelta + fore + Turn(RigJoint.NearHand) + Turn(RigJoint.Pickaxe);
            Vector2 blade = goal.normalized * d - Dir(aim) * a;
            chWant[RigClipLibrary.ChTurn(RigJoint.NearUpperArm)] += upperDelta * weight;
            chWant[RigClipLibrary.ChTurn(RigJoint.Pickaxe)] += Mathf.DeltaAngle(wrist + Deg(ToolTip), Deg(blade)) * weight;
        }

        /// <summary>Where in the clip (0..1): the step cycle for walking and climbing, the swing for work, else the clock.</summary>
        private static float ClipTime(AnimState state, RigClipLibrary.Entry e, float cycle, float time, float swing)
        {
            switch (state)
            {
                case AnimState.Walk:
                case AnimState.Climb:
                case AnimState.Ladder:
                    return cycle;
                case AnimState.Mine:
                case AnimState.Build:
                case AnimState.Throw:
                    return swing;
                default:
                    return time / Mathf.Max(0.0001f, e.length);
            }
        }

        /// <summary>Capture only (PixelCapture.RestPose): every pose value zero, no squash, facing kept; the next real pose starts fresh.</summary>
        private void HoldRest(int facing)
        {
            for (int i = 0; i < ValueCount; i++)
            {
                shown[i] = 0f;
            }
            posed = false;
            rotValid = false;
            heldValid = false;
            if (visual != null)
            {
                visual.localScale = new Vector3(facing >= 0 ? 1f : -1f, 1f, 1f);
            }
            posValid = false;
            for (int j = 0; j < (int)RigJoint.Count; j++)
            {
                // Clips may move any part: all go back to rest.
                Offset((RigJoint)j, 0f, 0f);
                Rot((RigJoint)j, 0f);
            }
            Rot(RigJoint.Torso, 0f);
            Rot(RigJoint.Head, 0f);
            Rot(RigJoint.NearUpperArm, 0f);
            Rot(RigJoint.NearForearm, 0f);
            Rot(RigJoint.FarUpperArm, 0f);
            Rot(RigJoint.FarForearm, 0f);
            Rot(RigJoint.NearUpperLeg, 0f);
            Rot(RigJoint.NearLowerLeg, 0f);
            Rot(RigJoint.FarUpperLeg, 0f);
            Rot(RigJoint.FarLowerLeg, 0f);
            Rot(RigJoint.Pickaxe, 0f);
            Rot(RigJoint.NearBoot, 0f);
            Rot(RigJoint.FarBoot, 0f);
            Rot(RigJoint.AntennaFar, 0f);
            Rot(RigJoint.AntennaNear, 0f);
        }

        /// <summary>
        /// Joint offsets move by whole art texels (0.01 rig metres) so unrotated parts keep their texel edges on the screen grid
        /// while bobbing (critique X1, V1: the amplitude changes by at most half a texel). Off only for capture A/B runs.
        /// Used where the pose is not on the pixel grid (PoseOnPixels off, rigs outside the world view).
        /// </summary>
        public static bool OffsetsOnArtTexels = true;
        /// <summary>Squash in whole-pixel steps of body height for every rig (capture A/B of px1). World rigs do it with PoseOnPixels.</summary>
        public static bool SquashInPixelSteps;
        /// <summary>
        /// World rigs show a new pose only once some texel would move a whole screen pixel (fix round 2, QA X1; round 1 rounded
        /// each value on its own). The motion keeps its size and timing to within a pixel; what goes is the sub-pixel reshuffle
        /// of texels on every frame. Off only for capture A/B runs (-dmPixelNoPoseQuant).
        /// </summary>
        public static bool PoseOnPixels = true;
        /// <summary>Body height in screen pixels this frame, set by CharacterViewManager before any rig is posed.</summary>
        public static double BodyPixels;
        /// <summary>Screen pixels per rig metre this frame (zoom x VisualScale), set by CharacterViewManager; 0 = unknown.</summary>
        public static double RigPixels;

        /// <summary>
        /// World rigs (fix round 2, QA X1): true while no texel of the shown pose is PoseStepPixels from where this frame's
        /// pose puts it, so nothing is written. Otherwise this frame's pose, exact, becomes the shown one: every part moves
        /// on the same frame and only along the pose's own motion.
        /// </summary>
        private bool PoseHeld(int facing)
        {
            double r = RigPixels;
            if (heldValid && facing == heldFacing && BodyPixels == heldBody && r == heldRig && reach != null)
            {
                // An upper bound: squash moves the top of the body by its change of height, an offset moves its part, a turn
                // moves the farthest texel below the joint by reach x angle.
                double d = System.Math.Abs(pose[0] - held[0]) * BodyPixels;
                for (int k = 1; k < FirstTurn; k++)
                {
                    d += System.Math.Abs(pose[k] - held[k]) * r;
                }
                for (int k = FirstTurn; k < PoseCount; k++)
                {
                    d += System.Math.Abs(pose[k] - held[k]) * reach[(int)Turned[k - FirstTurn]] * r * 0.017453292519943295;
                }
                if (d < PoseStepPixels)
                {
                    return true;
                }
            }
            System.Array.Copy(pose, held, PoseCount);
            heldFacing = facing;
            heldBody = BodyPixels;
            heldRig = r;
            heldValid = true;
            return false;
        }

        /// <summary>PoseHeld for a clip pose: every joint's offset and turn counts.</summary>
        private bool ClipPoseHeld(int facing)
        {
            double r = RigPixels;
            if (heldValid && facing == heldFacing && BodyPixels == heldBody && r == heldRig && reach != null)
            {
                double d = System.Math.Abs(pose[0] - held[0]) * BodyPixels;
                for (int j = 0; j < (int)RigJoint.Count; j++)
                {
                    int k = j * 3;
                    d += (System.Math.Abs(jointPose[k] - heldJoint[k]) + System.Math.Abs(jointPose[k + 1] - heldJoint[k + 1])) * r;
                    d += System.Math.Abs(jointPose[k + 2] - heldJoint[k + 2]) * reach[j] * r * 0.017453292519943295;
                }
                if (d < PoseStepPixels)
                {
                    return true;
                }
            }
            held[0] = pose[0];
            System.Array.Copy(jointPose, heldJoint, JointValues);
            heldFacing = facing;
            heldBody = BodyPixels;
            heldRig = r;
            heldValid = true;
            return false;
        }

        /// <summary>Writes a clip pose: only the parts some clip moves, and only when they changed.</summary>
        private void ShowClipPose(int facing)
        {
            if (visual != null)
            {
                visual.localScale = new Vector3((facing >= 0 ? 1f : -1f) * scaleShown, 1f + pose[0], 1f);
            }
            if (jointMoves == null)
            { return; }
            for (int j = 0; j < (int)RigJoint.Count; j++)
            {
                RigJoint joint = (RigJoint)j;
                int k = j * 3;
                int m = jointMoves[j];
                float dx = jointPose[k];
                if (joint == RigJoint.Backpack && backShown)
                {
                    // Seen from behind the pack hangs centred on the back, wherever the clip puts it.
                    dx = backPackDx;
                }
                else if (joint == RigJoint.Backpack && dots != null)
                {
                    // The authored front clip centres the old wide pack. The compact
                    // side-view drawing pivots at the shoulder strap instead.
                    dx += Rest(joint).x;
                }
                if ((m & 1) != 0 || joint == RigJoint.Backpack)
                {
                    if (!posValid || dx != posShownX[j] || jointPose[k + 1] != posShownY[j])
                    {
                        posShownX[j] = dx;
                        posShownY[j] = jointPose[k + 1];
                        Offset(joint, dx, jointPose[k + 1]);
                    }
                }
                if ((m & 2) != 0)
                {
                    Rot(joint, jointPose[k + 2]);
                }
            }
            posValid = true;
            rotValid = true;
        }

        private void ShowPose(int facing)
        {
            posValid = false;
            float squash = pose[0];
            if (visual != null)
            {
                // Squash and stretch about the feet, keeping the volume: shorter is wider.
                visual.localScale = new Vector3((facing >= 0 ? 1f : -1f) * scaleShown, 1f + squash, 1f);
            }
            Offset(RigJoint.Pelvis, pose[1], pose[2]);
            Offset(RigJoint.Backpack, backShown ? backPackDx : 0f, pose[3]);
            Offset(RigJoint.Helmet, 0f, pose[4]);
            for (int k = FirstTurn; k < PoseCount; k++)
            {
                Rot(Turned[k - FirstTurn], pose[k]);
            }
            rotValid = true;
        }

        private float OnArtTexels(float v)
        {
            if (OnPixelGrid && PoseOnPixels && RigPixels > 0.0)
            {
                // Whole screen pixels: an unturned part bobs by whole pixels and keeps its texels.
                return (float)(System.Math.Round(v * RigPixels) / RigPixels);
            }
            if (!OffsetsOnArtTexels)
            { return v; }
            return Mathf.Round(v * 100f) * 0.01f;
        }

        /// <summary>Transparent border of every character part sprite (rig metres, two art dots): the drawn boot ends this far inside its rect.</summary>
        private const float ArtPadding = 0.06f;
        /// <summary>A lifted boot hangs at most this far toe down or toe up (degrees); a planted one is level.</summary>
        private const float BootToeDown = 28f;
        private const float BootToeUp = 12f;

        /// <summary>
        /// The boot's own turn (degrees) for a leg at these thigh and shin turns. Left alone, a boot turns with its shin, so
        /// a bent knee pushed the toe under the floor (11 art pixels on the back foot of a walk, 4 at the low point of a
        /// breath). The boot is turned back toward level, and as far as it takes for its sole to stay on or above the
        /// ground line it stands on at rest. In the air it only keeps to the limits.
        /// </summary>
        private float BootTurn(RigJoint boot, float thigh, float shin, float pelvisDy, AnimState state)
        {
            float legTurn = thigh + shin;
            float tilt = Mathf.Clamp(legTurn, -BootToeDown, BootToeUp);
            if (state == AnimState.Fall || jointSprites == null)
            { return tilt - legTurn; }
            SpriteRenderer sr = jointSprites[(int)boot];
            if (sr == null || sr.sprite == null)
            { return tilt - legTurn; }
            if (state == AnimState.Climb || state == AnimState.Ladder)
            {
                // On a rung or against the wall the sole is flat.
                return -legTurn;
            }
            Bounds b = sr.sprite.bounds;
            float sole = -(b.min.y + ArtPadding);
            float toe = b.max.x - ArtPadding;
            float heel = -(b.min.x + ArtPadding);
            float upper = Mathf.Abs(Rest(boot == RigJoint.NearBoot ? RigJoint.NearLowerLeg : RigJoint.FarLowerLeg).y);
            float lower = Mathf.Abs(Rest(boot).y);
            // How far the ankle is above where it rests (rig metres). The sole may come down by that much and no more.
            float lift = pelvisDy + upper * (1f - Mathf.Cos(thigh * Mathf.Deg2Rad)) + lower * (1f - Mathf.Cos(legTurn * Mathf.Deg2Rad));
            for (int i = 0; i < 6; i++)
            {
                float r = tilt * Mathf.Deg2Rad;
                float low = Mathf.Max(toe * Mathf.Sin(-r), heel * Mathf.Sin(r)) + sole * Mathf.Cos(r) - sole;
                if (low <= lift + 1e-4f)
                { break; }
                tilt = i == 5 ? 0f : tilt * 0.5f;
            }
            return tilt - legTurn;
        }

        /// <summary>Both knees bend by this much (degrees) to lower the hips by drop (rig meters) with the boots staying on the ground.</summary>
        private float KneeBend(float drop)
        {
            float leg = Mathf.Abs(Rest(RigJoint.NearLowerLeg).y) + Mathf.Abs(Rest(RigJoint.NearBoot).y);
            if (leg < 1e-4f || drop <= 0f)
            { return 0f; }
            return Mathf.Acos(Mathf.Clamp(1f - drop / leg, 0.2f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>Lean that suits a target: into low ones, slightly back for high ones. Small, because the head is half the body.</summary>
        private float LeanFor(Vector2 strike)
        {
            Vector2 shoulderRest = ShoulderAt(RigJoint.NearUpperArm, 0f, 0f);
            float aim = Deg(new Vector2(Mathf.Max(Mathf.Abs(strike.x - shoulderRest.x), 0.05f), strike.y - shoulderRest.y));
            return Mathf.Clamp(-aim * 0.14f, -4f, 9f);
        }

        /// <summary>At work the feelers go with the body: thrown back as it leans in, whipped forward as it squashes on the blow.</summary>
        private float WorkAntenna()
        {
            return Mathf.Clamp(0.6f * want[Lean] + 60f * want[Squash], -8f, 8f);
        }

        private void FarArm(float farGripWeight)
        {
            float upper;
            float fore;
            SolveFarArm(want[Lean], want[NearUpper], want[NearFore], want[Tool], FarGripOf(toolStyle), out upper, out fore);
            want[FarUpper] = Mathf.Lerp(-4f, upper, farGripWeight);
            want[FarFore] = Mathf.Lerp(8f, fore, farGripWeight);
        }

        /// <summary>
        /// Pickaxe: crouch and haul it back over the shoulder (anticipation), whip it down while the body stretches into
        /// the blow, squash and rattle on the rock, then settle. The tip is exactly on the cell at the impact.
        /// </summary>
        private void MinePickaxe(float swing, float impactAt, Vector2 strike)
        {
            float leanHit = LeanFor(strike);
            float armHit;
            float toolHit;
            Vector2 bodyShift;
            SolveStrike(strike, leanHit, SwingTip, out armHit, out toolHit, out bodyShift);
            // The wind-up lifts the tool over the shoulder; for targets above the shoulder it drops low instead, so the
            // strike still travels toward the target.
            float armUp = armHit <= 100f ? armHit + 125f : armHit - 78f;
            float toolUp = armHit <= 100f ? toolHit + 32f : toolHit - 32f;
            float foreUp = 26f;
            const float armRest = 12f;
            float carry = CarryAngle(toolStyle);
            float rise = Mathf.DeltaAngle(armHit, RaiseArm);
            if (armHit <= 100f && rise >= 0f)
            {
                // Key pose 2: the hand stops below the chin and the pick stands up ahead of the helmet's brim.
                // Higher, the short arm put the hand on the face and the pick behind the head, hidden.
                armUp = armHit + rise;
                foreUp = RaiseFore;
                toolUp = toolHit + Mathf.DeltaAngle(toolHit, 82f - armUp - foreUp - Deg(SwingTip) - 6f);
            }
            float wind = Mathf.Max(0.05f, impactAt * 0.64f);
            float arm;
            float toolRot;
            float lean;
            float fore;
            float shiftWeight = 0f;
            float squash;
            float sink;
            if (swing < wind)
            {
                float t = swing / wind;
                float a = EaseOutBack(t);
                arm = Mathf.LerpUnclamped(armRest, armUp, a);
                toolRot = Mathf.LerpUnclamped(carry, toolUp, a);
                lean = Mathf.Lerp(0f, -6f, Ease(t));
                fore = Mathf.Lerp(8f, foreUp, Ease(t));
                squash = -0.06f * Ease(t);
                sink = -0.02f * Ease(t);
            }
            else if (swing < impactAt)
            {
                float t = (swing - wind) / Mathf.Max(0.01f, impactAt - wind);
                float a = t * t * t;
                arm = Mathf.Lerp(armUp, armHit, a);
                toolRot = Mathf.Lerp(toolUp, toolHit, a);
                lean = Mathf.Lerp(-6f, leanHit, a);
                fore = Mathf.Lerp(foreUp, 0f, a);
                shiftWeight = a;
                // From the crouch into a stretch that is spent exactly as the tip arrives.
                squash = Mathf.Lerp(-0.06f, 0f, t) + 0.09f * Mathf.Sin(Mathf.PI * t) * t;
                sink = -0.02f * (1f - t);
            }
            else
            {
                float t = Mathf.Clamp01((swing - impactAt) / Mathf.Max(0.01f, 1f - impactAt));
                // Stuck in the rock for a moment (hit squash, handle rattle), then back to the carry with a small rebound.
                float back = Ease((t - 0.2f) / 0.8f);
                float rattle = Mathf.Exp(-11f * t) * Mathf.Sin(70f * t);
                arm = Mathf.Lerp(armHit, armRest, back) + 5f * rattle;
                toolRot = Mathf.Lerp(toolHit, carry, back) + 4f * rattle;
                lean = Mathf.Lerp(leanHit, 0f, back);
                fore = Mathf.Lerp(0f, 8f, back);
                shiftWeight = 1f - back;
                squash = -0.07f * Bump(t, 0.2f) + 0.03f * Bump(t - 0.2f, 0.3f);
                sink = 0f;
            }
            // Behind the head once on the way up and in front again on the way down; never after the impact, so the
            // rattle cannot make it flicker.
            toolOverShoulder = swing < impactAt && armHit <= 100f && arm > 96f;
            want[NearUpper] = arm;
            want[NearFore] = fore;
            want[Tool] = toolRot;
            want[Lean] = lean;
            want[Head] = lean * 0.4f;
            // The body steps back from a cell that is too close for the tool and stretches toward one that is too far.
            want[PX] = bodyShift.x * shiftWeight;
            want[PY] = bodyShift.y * shiftWeight + sink;
            want[Squash] = squash;
            want[NearThigh] = 6f;
            want[FarThigh] = -8f;
            want[NearShin] = -4f;
            want[FarShin] = -2f;
            want[Pack] = -squash * 0.15f;
            FarArm(1f);
        }

        /// <summary>
        /// Shovel: draw it back with bent knees, drive the blade into the cell, stand on it for a beat, lever the load
        /// up and turn it out, then back to the carry. Never over the shoulder: a shovel is pushed, not swung. The blade's
        /// point is exactly on the cell at the impact.
        /// </summary>
        private void MineShovel(float swing, float impactAt, Vector2 strike)
        {
            float leanHit = LeanFor(strike) + 3f;
            float armHit;
            float toolHit;
            Vector2 bodyShift;
            SolveStrike(strike, leanHit, SwingTip, out armHit, out toolHit, out bodyShift);
            // Drawn back the way the thrust will come from; for a target above the shoulder that is from below.
            // By the height of the cell, not by the arm's angle: a low cell far ahead also puts the arm past 100.
            float side = strike.y <= ShoulderAt(RigJoint.NearUpperArm, leanHit, 0f).y + 0.1f ? 1f : -1f;
            // Raised with the hand below the chin and the blade standing up past the helmet's brim (key pose 2): the
            // shovel is seen whole and nothing crosses the face. Each angle goes the short way to its place and no
            // further than a real raise, so a cell at the boots cannot send the arm round behind the back.
            const float leanBack = -5f;
            float carry = CarryAngle(toolStyle);
            float foreBack = side > 0f ? RaiseFore : 20f;
            float armBack = side > 0f ? armHit + Mathf.Clamp(Mathf.DeltaAngle(armHit, RaiseArm), -75f, 75f) : armHit - 38f;
            float toolBack = side > 0f ? toolHit + Mathf.Clamp(Mathf.DeltaAngle(toolHit, 82f - armBack - foreBack - Deg(SwingTip) + leanBack), -120f, 120f) : toolHit - 10f;
            // The load comes up on the blade, low and level, and is turned out ahead (key pose 4): never as high as the raise.
            float armLift = armHit + 12f * side;
            float toolLift = toolHit + 20f * side;
            const float armRest = 12f;
            float wind = Mathf.Max(0.05f, impactAt * 0.6f);
            float arm;
            float toolRot;
            float lean;
            float fore;
            float shiftWeight;
            float squash;
            float sink;
            float knee;
            if (swing < wind)
            {
                float t = Ease(swing / wind);
                float a = EaseOutBack(swing / wind);
                arm = Mathf.LerpUnclamped(armRest, armBack, a);
                toolRot = Mathf.LerpUnclamped(carry, toolBack, a);
                lean = Mathf.Lerp(0f, leanBack, t);
                fore = Mathf.Lerp(8f, foreBack, t);
                shiftWeight = 0f;
                squash = -0.05f * t;
                sink = -0.015f * t;
                knee = t;
            }
            else if (swing < impactAt)
            {
                float t = (swing - wind) / Mathf.Max(0.01f, impactAt - wind);
                float a = t * t * t;
                arm = Mathf.Lerp(armBack, armHit, a);
                toolRot = Mathf.Lerp(toolBack, toolHit, a);
                lean = Mathf.Lerp(leanBack, leanHit, a);
                fore = Mathf.Lerp(foreBack, 0f, a);
                shiftWeight = a;
                squash = Mathf.Lerp(-0.05f, 0f, t) + 0.06f * Mathf.Sin(Mathf.PI * t) * t;
                sink = -0.015f * (1f - t);
                knee = 1f;
            }
            else
            {
                float t = Mathf.Clamp01((swing - impactAt) / Mathf.Max(0.01f, 1f - impactAt));
                // In the ground for a beat with the weight on it, then the load is levered up and the shovel comes home.
                float lift = Ease((t - 0.25f) / 0.35f);
                float home = Ease((t - 0.62f) / 0.38f);
                float thud = Mathf.Exp(-14f * t) * Mathf.Sin(40f * t);
                arm = Mathf.Lerp(Mathf.Lerp(armHit, armLift, lift), armRest, home) + 2f * thud;
                // A flick as the load leaves the blade.
                toolRot = Mathf.Lerp(Mathf.Lerp(toolHit, toolLift, lift), carry, home) + 1.5f * thud + 8f * side * Bump(t - 0.3f, 0.25f);
                lean = Mathf.Lerp(Mathf.Lerp(leanHit, 2f, lift), 0f, home);
                fore = Mathf.Lerp(0f, 8f, home);
                shiftWeight = (1f - 0.5f * lift) * (1f - home);
                squash = -0.06f * Bump(t, 0.25f) + 0.04f * Bump(t - 0.25f, 0.35f);
                sink = 0f;
                knee = 1f - home;
            }
            toolOverShoulder = false;
            want[NearUpper] = arm;
            want[NearFore] = fore;
            want[Tool] = toolRot;
            want[Lean] = lean;
            want[Head] = lean * 0.4f;
            want[PX] = bodyShift.x * shiftWeight;
            want[PY] = bodyShift.y * shiftWeight + sink;
            want[Squash] = squash;
            // One foot forward, knees bent while the weight is on the shovel.
            want[NearThigh] = 6f + 8f * knee;
            want[FarThigh] = -8f - 6f * knee;
            want[NearShin] = -4f - 4f * knee;
            want[FarShin] = -2f - 2f * knee;
            want[Pack] = -squash * 0.15f;
            FarArm(1f);
        }

        /// <summary>
        /// Throw: the stick is drawn back low behind the body, which leans well away from the throw, and held there for a
        /// beat (wind-up); the arm whips forward and is straight out ahead at ThrowWind, where the stick leaves the hand;
        /// the body follows through a step and comes back to rest. The hand never rises onto the face: how high the
        /// throw goes is shown by the body. aim is the throw's direction, facing-local.
        /// </summary>
        private void PoseThrow(float swing, Vector2 aim)
        {
            float aimDeg = Mathf.Clamp(Deg(new Vector2(Mathf.Max(aim.x, 0.05f), aim.y)), -50f, 75f);
            // 90 is straight ahead.
            float armGo = Mathf.Min(88f + aimDeg * 0.35f, 95f);
            float armEnd = armGo - 45f;
            float leanGo = 6f - aimDeg * 0.12f;
            const float armBack = -105f;
            const float armRest = 12f;
            const float leanBack = -17f;
            float drawn = ThrowWind * 0.35f;
            float held = ThrowWind * 0.72f;
            float arm;
            float fore;
            float lean;
            float far;
            float squash;
            float sink;
            float step;
            if (swing < held)
            {
                float t = Ease(swing / drawn);
                float a = EaseOutBack(swing / drawn);
                arm = Mathf.LerpUnclamped(armRest, armBack, a);
                fore = Mathf.Lerp(8f, 0f, t);
                lean = Mathf.Lerp(0f, leanBack, t);
                far = Mathf.Lerp(-4f, 96f, t);
                squash = -0.09f * t;
                sink = -0.025f * t;
                step = -0.05f * t;
            }
            else if (swing < ThrowWind)
            {
                float t = (swing - held) / (ThrowWind - held);
                float a = t * t;
                arm = Mathf.Lerp(armBack, armGo, a);
                fore = 0f;
                lean = Mathf.Lerp(leanBack, leanGo, a);
                far = Mathf.Lerp(96f, 10f, a);
                squash = Mathf.Lerp(-0.09f, 0.06f, a);
                sink = -0.025f * (1f - a);
                step = Mathf.Lerp(-0.05f, 0.035f, a);
            }
            else
            {
                float t = (swing - ThrowWind) / (1f - ThrowWind);
                float follow = 1f - (1f - Mathf.Clamp01(t / 0.25f)) * (1f - Mathf.Clamp01(t / 0.25f));
                float home = Ease((t - 0.5f) / 0.5f);
                arm = Mathf.Lerp(Mathf.Lerp(armGo, armEnd, follow), armRest, home);
                fore = Mathf.Lerp(0f, 8f, home);
                lean = Mathf.Lerp(Mathf.Lerp(leanGo, leanGo + 6f, follow), 0f, home);
                far = Mathf.Lerp(Mathf.Lerp(10f, -40f, follow), -4f, home);
                squash = 0.06f * (1f - follow) - 0.03f * Bump(t - 0.25f, 0.25f);
                sink = 0f;
                step = Mathf.Lerp(0.035f, 0.05f, follow) * (1f - home);
            }
            want[NearUpper] = arm;
            want[NearFore] = fore;
            want[FarUpper] = far;
            want[FarFore] = 14f;
            want[Lean] = lean;
            want[Head] = lean * 0.4f - aimDeg * 0.1f * Mathf.Clamp01(swing / ThrowWind);
            want[PX] = step;
            want[PY] = sink;
            want[Squash] = squash;
            // A stride into the throw.
            float stride = Mathf.Clamp01(step / 0.05f);
            want[NearThigh] = 6f + 12f * stride;
            want[FarThigh] = -8f - 8f * stride;
            want[NearShin] = -4f - 4f * stride;
            want[FarShin] = -2f;
            want[Pack] = -squash * 0.15f;
        }

        /// <summary>
        /// Drill: bring it up and aim, shove the bit into the cell, lean on it while everything rattles, pull it out.
        /// The bit is exactly on the cell at the impact and stays in it while it works.
        /// </summary>
        private void MineDrill(float time, float swing, float impactAt, Vector2 strike, float carry, float heft)
        {
            float leanHit = LeanFor(strike) + 2f + 3f * heft;
            Vector2 shoulder = ShoulderAt(RigJoint.NearUpperArm, leanHit, 0f);
            float aim;
            float pull;
            float rattle;
            float shiftWeight;
            float squash;
            if (swing < impactAt)
            {
                float pre = swing / Mathf.Max(0.01f, impactAt);
                float thrust = Mathf.Clamp01((pre - 0.5f) / 0.5f);
                aim = EaseOutBack(pre / 0.5f);
                // Held back, then driven in faster and faster.
                pull = 0.22f * (1f - thrust * thrust * thrust);
                rattle = 0.25f * thrust;
                shiftWeight = thrust * thrust * thrust;
                squash = -0.05f * Ease(pre / 0.5f) * (1f - thrust) + 0.06f * Mathf.Sin(Mathf.PI * thrust) * thrust;
            }
            else
            {
                float post = Mathf.Clamp01((swing - impactAt) / Mathf.Max(0.01f, 1f - impactAt));
                if (post < 0.6f)
                {
                    float ramp = Mathf.Clamp01(post * 9f);
                    aim = 1f;
                    pull = 0.016f * ramp * Mathf.Sin(time * 150f);
                    rattle = ramp;
                    shiftWeight = 1f;
                    squash = 0.012f * ramp * Mathf.Sin(time * 95f);
                }
                else
                {
                    float back = Ease((post - 0.6f) / 0.4f);
                    aim = 1f - back;
                    pull = 0.22f * back;
                    rattle = 0f;
                    shiftWeight = 1f - back;
                    squash = 0.03f * Bump(post - 0.6f, 0.4f);
                }
            }
            // The body rocks back while aiming and throws its weight forward with the thrust. The arm is solved for a
            // target moved the other way, so the bit still travels the same line and ends on the cell.
            float lunge = swing < impactAt ? Mathf.Lerp(-0.09f, 0.05f, shiftWeight) * Mathf.Clamp01(aim) : 0.05f * Mathf.Clamp01(aim);
            float arm;
            float toolRot;
            Vector2 bodyShift;
            // Pulled back along the line from the shoulder to the cell, never so far that the line would flip through
            // the shoulder (a cell right in front of the chest).
            Vector2 cell = strike - new Vector2(lunge, 0f);
            Vector2 along = cell - shoulder;
            float reach = along.magnitude;
            along = reach < 1e-4f ? Vector2.right : along / reach;
            if (pull > 0f)
            {
                pull = Mathf.Min(pull, Mathf.Max(0f, reach - Mathf.Abs(ArmLength() - DrillTip.magnitude) - 0.02f));
            }
            SolveStrike(cell - along * pull, leanHit, DrillTip, out arm, out toolRot, out bodyShift);
            // The drill's solutions lie between about -90 and -270 degrees: kept on one branch, so the blend with the
            // carry angle never jumps across the +-180 seam.
            if (toolRot > 90f)
            {
                toolRot -= 360f;
            }
            // The shoulder sits lower and the arm is shorter than on the old figure: the body may come this much further
            // so that the bit ends on the same cells as before.
            bodyShift = Vector2.ClampMagnitude(bodyShift, 0.5f);
            // A heavy machine shakes the miner more, and a little slower.
            float shake = rattle * (1f + 0.6f * heft) * Mathf.Sin(time * (130f - 30f * heft));
            want[NearUpper] = Mathf.LerpUnclamped(4f, arm, aim);
            want[NearFore] = Mathf.LerpUnclamped(8f, 0f, aim);
            want[Tool] = Mathf.LerpUnclamped(carry, toolRot, aim) + 1.6f * shake;
            want[Lean] = leanHit * Mathf.Clamp01(aim);
            want[Head] = want[Lean] * 0.4f + 1.2f * rattle * Mathf.Sin(time * 110f);
            want[PX] = bodyShift.x * shiftWeight + lunge;
            want[PY] = bodyShift.y * shiftWeight;
            want[Squash] = squash;
            // Braced: feet apart, knees a little bent.
            float brace = Mathf.Clamp01(aim);
            float wide = 1f + 0.35f * heft;
            want[NearThigh] = 14f * brace * wide;
            want[FarThigh] = -16f * brace * wide;
            want[NearShin] = -6f * brace * wide;
            want[FarShin] = -4f * brace * wide;
            want[Pack] = 0.006f * shake;
            want[HelmetDy] = 0.006f * (1f + 0.8f * heft) * rattle * Mathf.Sin(time * 120f);
            FarArm(brace);
        }

        /// <summary>
        /// Laser cutter: level it at the target at arm's length, brace and tremble while it charges, then take the kick of
        /// the shot and settle. It never touches the rock: the beam does the cutting.
        /// </summary>
        private void MineLaser(float time, float swing, float impactAt, Vector2 strike, float carry)
        {
            Vector2 shoulder = ShoulderAt(RigJoint.NearUpperArm, 0f, 0f);
            Vector2 toward = strike - shoulder;
            float gap = toward.magnitude;
            toward = gap < 1e-3f ? Vector2.right : toward / gap;
            // Held short of the rock: at full reach for far cells, pulled in for near ones, and the body steps back from
            // a cell too close even for that.
            const float standOff = 0.14f;
            const float minReach = 0.45f;
            float full = ArmLength() + LaserTip.magnitude - 0.04f;
            float hold = Mathf.Clamp(gap - standOff, minReach, full);
            Vector2 stepBack = Vector2.ClampMagnitude(toward * Mathf.Min(0f, gap - standOff - minReach), 0.3f);
            float arm;
            float toolRot;
            Vector2 unused;
            SolveStrike(shoulder + toward * hold, 0f, LaserTip, out arm, out toolRot, out unused);
            float aim;
            float charge = 0f;
            float kick = 0f;
            if (swing < impactAt)
            {
                float pre = swing / Mathf.Max(0.01f, impactAt);
                aim = EaseOutBack(pre / 0.45f);
                charge = Mathf.Clamp01((pre - 0.45f) / 0.55f);
            }
            else
            {
                float post = Mathf.Clamp01((swing - impactAt) / Mathf.Max(0.01f, 1f - impactAt));
                kick = Mathf.Exp(-8f * post);
                aim = 1f - Ease((post - 0.5f) / 0.5f);
            }
            float tremble = charge * charge * Mathf.Sin(time * 85f);
            want[NearUpper] = Mathf.LerpUnclamped(4f, arm, aim) + 0.8f * tremble + 13f * kick * Mathf.Clamp01(aim);
            want[NearFore] = Mathf.LerpUnclamped(8f, 0f, aim);
            want[Tool] = Mathf.LerpUnclamped(carry, toolRot, aim) + 8f * kick * Mathf.Clamp01(aim);
            want[Lean] = 4f * charge - 9f * kick;
            want[Head] = 1.5f * charge - 5f * kick;
            want[PX] = stepBack.x * Mathf.Clamp01(aim) + 0.02f * charge - 0.07f * kick;
            want[PY] = Mathf.Min(0f, stepBack.y) * Mathf.Clamp01(aim);
            want[Squash] = -0.04f * charge + 0.05f * kick;
            float brace = Mathf.Clamp01(aim);
            want[NearThigh] = 12f * brace;
            want[FarThigh] = -14f * brace;
            want[NearShin] = -5f * brace;
            want[FarShin] = -3f * brace;
            want[Pack] = 0.02f * kick;
            want[HelmetDy] = 0.012f * kick + 0.003f * tremble;
            FarArm(brace);
        }

        /// <summary>Mining charge: crouch and set it down with both hands, press it in, then hop back out of the way.</summary>
        private void MineCharge(float swing, float impactAt, Vector2 strike, float carry)
        {
            float arm;
            float toolRot;
            Vector2 reach;
            SolveStrike(strike, 8f, ChargeTip, out arm, out toolRot, out reach);
            // The arms are short: the body crouches (and leans) most of the way to the spot.
            reach = Vector2.ClampMagnitude(reach, 0.26f);
            float plant;
            float hop = 0f;
            float press = 0f;
            if (swing < impactAt)
            {
                plant = Ease(swing / Mathf.Max(0.01f, impactAt));
            }
            else
            {
                float post = Mathf.Clamp01((swing - impactAt) / Mathf.Max(0.01f, 1f - impactAt));
                press = Bump(post, 0.2f);
                float back = Ease((post - 0.2f) / 0.6f);
                plant = 1f - back;
                hop = Mathf.Sin(Mathf.PI * back);
            }
            want[NearUpper] = Mathf.Lerp(4f, arm, plant);
            want[NearFore] = Mathf.Lerp(8f, 0f, plant);
            want[Tool] = Mathf.Lerp(carry, toolRot, plant);
            want[Lean] = 10f * plant + 3f * press - 5f * hop;
            want[Head] = 4f * plant;
            want[PX] = reach.x * 0.6f * plant - 0.06f * hop;
            want[PY] = Mathf.Min(0f, reach.y) * plant - 0.04f * plant + 0.05f * hop;
            want[Squash] = -0.08f * plant - 0.03f * press + 0.07f * hop;
            want[Pack] = 0.02f * hop;
            want[HelmetDy] = 0.012f * hop;
            FarArm(plant);
        }
    }
}
