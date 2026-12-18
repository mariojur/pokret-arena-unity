using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// The movements of the rendered test person, used both to render the test video and to check the keeper against it.
    /// One loop of <see cref="Duration"/> seconds: stand, raise the right hand, step left and right, jump, rest.
    /// </summary>
    public static class TestMotion
    {
        public const float Duration = 6f, Fps = 15f;
        public const int FrameCount = (int)(Duration * Fps);
        public const float StepMetres = 0.7f, JumpMetres = 0.35f;

        /// <summary>Where the person stands, metres to their left (+x).</summary>
        public static float X(float t)
        {
            t = Mathf.Repeat(t, Duration);
            return t >= 2f && t < 4f ? StepMetres * Mathf.Sin(Mathf.PI * (t - 2f)) : 0f;
        }

        public static float Lift(float t)
        {
            t = Mathf.Repeat(t, Duration);
            return t >= 4.3f && t < 4.8f ? JumpMetres * Mathf.Sin(Mathf.PI * (t - 4.3f) / 0.5f) : 0f;
        }

        /// <summary>How far the right arm is raised, 0 down to 1 straight up.</summary>
        public static float RightArmUp(float t)
        {
            t = Mathf.Repeat(t, Duration);
            return Mathf.Clamp01(Mathf.Min((t - 1f) * 4f, (2f - t) * 4f));
        }
    }
}
