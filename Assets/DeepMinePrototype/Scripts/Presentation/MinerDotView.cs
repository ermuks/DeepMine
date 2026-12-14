using UnityEngine;

namespace DeepMine
{
    /// <summary>Bind the small pixel drawings to the authored bones, once per pooled rig.</summary>
    internal sealed class MinerDotView
    {
        private readonly SpriteRenderer[] parts;
        private readonly Sprite open, closed;
        private readonly float blinkOffset;
        private enum View { Unset, Front, OverShoulder, Ladder }
        private View view;

        internal MinerDotView(CharacterVisualRig rig, MinerPartAtlas atlas, int variant, SpriteRenderer[] joints)
        {
            parts = joints;
            int count = (int)RigJoint.Count;
            rig.backSprites = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                var joint = (RigJoint)i;
                parts[i].sprite = atlas.Front(variant, joint);
                rig.backSprites[i] = atlas.Rear(variant, joint);
            }
            SetView(View.Front);
            open = parts[(int)RigJoint.Head].sprite;
            closed = atlas.Blink(variant);
            blinkOffset = variant * .37f;
        }

        // The clips call the pick arm Near and the foreground support arm Far.
        // Mirroring changes screen sides but preserves their authored depth order.
        private void SetView(View next)
        {
            if (view == next) return;
            bool ladder = next == View.Ladder;
            bool front = next == View.Front;
            // Keep the support arm in front of the grip, even while both pass
            // behind the head during wind-up or behind the body on the ladder.
            int support = ladder ? 40 : front ? 730 : 550;
            for (int i = 0; i < parts.Length; i++)
            {
                var joint = (RigJoint)i;
                int depth = joint switch
                {
                    RigJoint.FarUpperLeg => 100,
                    RigJoint.FarLowerLeg => 110,
                    RigJoint.FarBoot => 120,
                    RigJoint.Backpack => ladder ? 510 : 200,
                    RigJoint.NearUpperLeg => 300,
                    RigJoint.NearLowerLeg => 310,
                    RigJoint.NearBoot => 320,
                    RigJoint.Pelvis => 400,
                    RigJoint.Neck => 410,
                    RigJoint.Torso => 420,
                    RigJoint.NearUpperArm => ladder ? 10 : 500,
                    RigJoint.NearForearm => ladder ? 20 : front ? 700 : 520,
                    RigJoint.Pickaxe => front ? 710 : 530,
                    RigJoint.NearHand => ladder ? 30 : front ? 720 : 540,
                    RigJoint.FarUpperArm => support,
                    RigJoint.FarForearm => support + 10,
                    RigJoint.FarHand => support + 20,
                    RigJoint.AntennaFar => 600,
                    RigJoint.AntennaNear => 610,
                    RigJoint.Head => 620,
                    RigJoint.Helmet => 630,
                    _ => throw new System.ArgumentOutOfRangeException(nameof(i))
                };
                if (view == View.Unset || parts[i].sortingOrder != depth) parts[i].sortingOrder = depth;
            }
            view = next;
        }

        internal void Update(AnimState state, float time, bool overShoulder)
        {
            SetView(state == AnimState.Ladder ? View.Ladder : overShoulder ? View.OverShoulder : View.Front);
            if (view == View.Ladder) return;
            SpriteRenderer face = parts[(int)RigJoint.Head];
            var eyes = state == AnimState.Idle && (time + blinkOffset) % 3.65f > 3.53f ? closed : open;
            if (face.sprite != eyes) face.sprite = eyes;
        }
    }
}
