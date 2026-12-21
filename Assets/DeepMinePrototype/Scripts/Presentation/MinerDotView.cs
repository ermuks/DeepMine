using UnityEngine;

namespace DeepMine
{
    internal enum MinerExpression
    {
        Normal, Smile, Tears, Annoyed, Angry, Flustered, Sleepy, Surprised, Proud
    }

    /// <summary>Bind the small pixel drawings to the authored bones, once per pooled rig.</summary>
    internal sealed class MinerDotView
    {
        private readonly SpriteRenderer[] parts;
        private readonly Sprite open, closed;
        private readonly MinerPartAtlas atlas;
        private readonly int outfit;
        private int stars=1;
        private MinerExpression mood;
        private bool still;
        private readonly float blinkOffset;
        private float phaseOffset;
        private enum View { Unset, Front, OverShoulder, Ladder }
        private View view;

        internal MinerDotView(CharacterVisualRig rig, MinerPartAtlas atlas, int variant, SpriteRenderer[] joints)
        {
            this.atlas = atlas;
            outfit=variant;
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

        // A rig may be pooled facing away. Keep the front cache used by
        // SetBack in sync, including when a promoted worker is still in focus.
        internal void SetStars(int value,bool back,Sprite[] frontCache,Sprite[] rear)
        {
            value=Mathf.Clamp(value,1,5);
            if(stars==value) return;
            stars=value;
            Refit(RigJoint.Helmet,back,frontCache,rear);
            Refit(RigJoint.Backpack,back,frontCache,rear);
            Refit(RigJoint.Torso,back,frontCache,rear);
        }

        private void Refit(RigJoint joint,bool back,Sprite[] frontCache,Sprite[] rear)
        {
            int i=(int)joint;
            var front=atlas.RankedPart(outfit,stars,joint,false);
            if (frontCache!=null) frontCache[i]=front;
            rear[i]=atlas.RankedPart(outfit,stars,joint,true);
            parts[i].sprite=back ? rear[i] : front;
        }

        internal void SetExpression(MinerExpression expression, bool reduceMotion, float phase)
        {
            mood = expression;
            still = reduceMotion;
            phaseOffset = phase;
        }

        private Sprite Eyes(AnimState state, float time)
        {
            if (mood == MinerExpression.Normal)
                return !still && state == AnimState.Idle && time % 3.65f > 3.53f ? closed : open;
            // Tiny accents follow the pose clock, so hovering and pausing freeze
            // the whole character together. No update loop or texture upload.
            bool accent = !still && (mood switch
            {
                MinerExpression.Smile => time % 1.32f > 1.04f,
                MinerExpression.Tears => time % .84f > .38f,
                MinerExpression.Annoyed => time % 2.4f > 1.8f,
                MinerExpression.Angry => time % 1.4f > 1.05f,
                MinerExpression.Flustered => time % 1.18f > .68f,
                MinerExpression.Sleepy => time % 2.5f > 1.27f,
                MinerExpression.Surprised => time % 1.8f > 1.66f,
                MinerExpression.Proud => time % 1.18f > .86f,
                _ => false
            });
            return atlas.Expression(mood, accent);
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
            var eyes = Eyes(state, time + blinkOffset + phaseOffset);
            if (face.sprite != eyes) face.sprite = eyes;
        }
    }
}
