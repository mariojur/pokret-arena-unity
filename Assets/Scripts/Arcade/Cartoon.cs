using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The family look of the people: a bigger, rounder head, larger hands and feet, so they read as cheerful
    /// stylised characters from across the room while their bodies still move exactly like the player's.
    /// Only the scale of end bones changes: limb lengths, and so the pose following, stay as they are.
    /// </summary>
    public static class Cartoon
    {
        public const float Head = 1.32f, Hands = 1.14f, Feet = 1.1f;

        public static void Apply(Animator animator)
        {
            if (animator == null || !animator.isHuman) return;
            Scale(animator, HumanBodyBones.Head, Head);
            Scale(animator, HumanBodyBones.LeftHand, Hands);
            Scale(animator, HumanBodyBones.RightHand, Hands);
            Scale(animator, HumanBodyBones.LeftFoot, Feet);
            Scale(animator, HumanBodyBones.RightFoot, Feet);
        }

        static void Scale(Animator animator, HumanBodyBones bone, float by)
        {
            var t = animator.GetBoneTransform(bone);
            // Once only, also when a character is set up again.
            if (t == null || t.localScale.x > 1.01f) return;
            t.localScale = Vector3.one * by;
        }
    }
}
