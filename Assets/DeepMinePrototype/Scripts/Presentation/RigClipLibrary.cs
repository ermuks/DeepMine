using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// Runtime copy of the character AnimationClips (Art/CharacterClips). The clips are the source: edit them in the
    /// Animation window and the editor rebuilds this asset (CharacterClipTools). At runtime nothing samples a clip; a rig
    /// reads these arrays (frame lerp), which costs less than an Animator per character.
    /// </summary>
    public sealed class RigClipLibrary : ScriptableObject
    {
        /// <summary>
        /// Per frame: Visual scale x, y; tool behind (0/1); then for every RigJoint its position x, y (rig metres from the
        /// rest pose) and its turn (degrees). Every curve a clip has on these is played, so what the Animation window shows
        /// is what the game shows.
        /// </summary>
        public const int Channels = ChJoints + (int)RigJoint.Count * 3;
        public const int ChScaleX = 0;
        public const int ChScaleY = 1;
        public const int ChToolBehind = 2;
        public const int ChJoints = 3;

        public static int ChX(RigJoint j)
        {
            return ChJoints + (int)j * 3;
        }

        public static int ChTurn(RigJoint j)
        {
            return ChJoints + (int)j * 3 + 2;
        }

        public static bool IsTurn(int c)
        {
            return c >= ChJoints && (c - ChJoints) % 3 == 2;
        }
        /// <summary>Tool keys: the rig's own pickaxe, a drawn tool picture on the older grip, then the drawn tools by style.</summary>
        public const int StyleAny = -1;
        public const int StyleOwnPickaxe = 0;
        public const int StyleDrawnPickaxe = 1;
        public const int StyleDrill = 2;
        public const int StylePowerDrill = 3;
        public const int StyleLaser = 4;
        public const int StyleCharge = 5;
        public const int StyleShovel = 6;
        /// <summary>Not an AnimState: the squash after a fall, played over a standing pose.</summary>
        public const int StateLand = 100;

        [Serializable]
        public sealed class Entry
        {
            public string clip;
            public int state;
            public int style;
            /// <summary>Mine and build: struck point (facing-local rig metres from the feet). Throw: aim direction.</summary>
            public Vector2 target;
            public bool hasTarget;
            public float length;
            public bool loop;
            public int frames;
            public float[] values;
        }

        public Entry[] entries = new Entry[0];
        /// <summary>Channels some clip has a curve for. The others stay at rest and are never written.</summary>
        public bool[] animated = new bool[0];

        [NonSerialized]
        private int[] active;
        [NonSerialized]
        private byte[] jointMoves;

        /// <summary>Per RigJoint: 1 if some clip moves it, 2 if some clip turns it (both: 3).</summary>
        public byte[] JointMoves
        {
            get
            {
                if (jointMoves == null)
                {
                    jointMoves = new byte[(int)RigJoint.Count];
                    for (int j = 0; j < jointMoves.Length; j++)
                    {
                        int c = ChX((RigJoint)j);
                        jointMoves[j] = (byte)((Animated(c) || Animated(c + 1) ? 1 : 0) | (Animated(c + 2) ? 2 : 0));
                    }
                }
                return jointMoves;
            }
        }

        public bool Animated(int c)
        {
            return c < animated.Length && animated[c];
        }

        /// <summary>The channels worth sampling: scale, tool behind and every animated one.</summary>
        public int[] Active
        {
            get
            {
                if (active == null)
                {
                    int n = 0;
                    for (int c = 0; c < Channels; c++)
                    {
                        if (c < ChJoints || Animated(c))
                        {
                            n++;
                        }
                    }
                    active = new int[n];
                    n = 0;
                    for (int c = 0; c < Channels; c++)
                    {
                        if (c < ChJoints || Animated(c))
                        {
                            active[n++] = c;
                        }
                    }
                }
                return active;
            }
        }

        private static RigClipLibrary instance;
        private Dictionary<int, List<Entry>> byKey;

        public static RigClipLibrary Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Resources.Load<RigClipLibrary>("CharacterClipLibrary");
                }
                return instance;
            }
        }

        /// <summary>Forget the loaded copy (the editor rebuilt it).</summary>
        public static void Reload()
        {
            if (instance != null)
            {
                instance.byKey = null;
                instance.active = null;
                instance.jointMoves = null;
            }
            instance = null;
        }

        private static int Key(int state, int style)
        {
            return state * 16 + style + 1;
        }

        /// <summary>The clips for this state and tool, the any-tool ones when there are none for the tool. Null: no clip.</summary>
        public List<Entry> Find(int state, int style)
        {
            if (byKey == null)
            {
                byKey = new Dictionary<int, List<Entry>>();
                for (int i = 0; i < entries.Length; i++)
                {
                    Entry e = entries[i];
                    // A library built with another channel layout is skipped until the editor rebuilds it.
                    if (e == null || e.values == null || e.frames < 1 || e.values.Length != e.frames * Channels)
                    { continue; }
                    List<Entry> list;
                    int k = Key(e.state, e.style);
                    if (!byKey.TryGetValue(k, out list))
                    {
                        list = new List<Entry>();
                        byKey[k] = list;
                    }
                    list.Add(e);
                }
            }
            List<Entry> found;
            if (byKey.TryGetValue(Key(state, style), out found))
            { return found; }
            if (byKey.TryGetValue(Key(state, StyleAny), out found))
            { return found; }
            return null;
        }

        /// <summary>
        /// Adds weight times the clip's values at u (0..1 of the clip) into dst. The angles in a clip run on without
        /// wrapping (the curves keep them continuous), so a plain lerp and a plain weighted sum are right.
        /// </summary>
        public static void SampleAdd(Entry e, float u, float weight, float[] dst, int[] channels)
        {
            int n = e.frames;
            float f;
            if (e.loop)
            {
                u -= Mathf.Floor(u);
                f = u * n;
            }
            else
            {
                f = (u < 0f ? 0f : (u > 1f ? 1f : u)) * (n - 1);
            }
            int a = (int)f;
            if (a > n - 1)
            {
                a = n - 1;
            }
            int b = e.loop ? (a + 1 == n ? 0 : a + 1) : (a + 1 < n ? a + 1 : n - 1);
            float t = f - a;
            float wa = weight * (1f - t);
            float wb = weight * t;
            float[] v = e.values;
            int oa = a * Channels;
            int ob = b * Channels;
            for (int i = 0; i < channels.Length; i++)
            {
                int c = channels[i];
                dst[c] += v[oa + c] * wa + v[ob + c] * wb;
            }
        }
    }
}
