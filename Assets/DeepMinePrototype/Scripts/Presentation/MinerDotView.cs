using UnityEngine;

namespace DeepMine
{
    /// <summary>Bind the small pixel drawings to the authored bones, once per pooled rig.</summary>
    internal sealed class MinerDotView
    {
        private readonly SpriteRenderer face;
        private readonly Sprite open, closed;
        private readonly float blinkOffset;

        internal MinerDotView(CharacterVisualRig rig, MinerPartAtlas atlas, int variant)
        {
            int count = (int)RigJoint.Count;
            rig.backSprites = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                var joint = (RigJoint)i;
                SpriteRenderer part = rig.Joint(joint).GetComponent<SpriteRenderer>();
                part.sprite = atlas.Front(variant, joint);
                rig.backSprites[i] = atlas.Rear(variant, joint);
                if (joint == RigJoint.NearHand) part.sortingOrder = RigSortOrder.Tool + 1;
                if (joint == RigJoint.Neck) part.sortingOrder = RigSortOrder.Torso - 1;
                if (joint == RigJoint.AntennaNear || joint == RigJoint.AntennaFar)
                    part.sortingOrder = RigSortOrder.Helmet - 1;
            }
            face = rig.Joint(RigJoint.Head).GetComponent<SpriteRenderer>();
            open = face.sprite;
            closed = atlas.Blink(variant);
            blinkOffset = variant * .37f;
        }

        // Facing, visibility, layering, rotation and translation all come from the rig.
        // Only the eyes need a picture change during a front-facing animation.
        internal void UpdateEyes(AnimState state, float time)
        {
            if (state == AnimState.Ladder) return;
            var eyes = state == AnimState.Idle && (time + blinkOffset) % 3.65f > 3.53f ? closed : open;
            if (face.sprite != eyes) face.sprite = eyes;
        }
    }
}
