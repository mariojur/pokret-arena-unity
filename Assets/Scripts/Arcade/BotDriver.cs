using System;
using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Moves a simulated person (<see cref="PoseSimulator"/>) so that their hands reach points in the game world:
    /// used by the games' test bots, for one player and for two.
    /// </summary>
    public static class BotDriver
    {
        /// <summary>World metres per metre of the simulated body (see <see cref="PoseSimulator"/> and <see cref="BodySpace"/>).</summary>
        public const float SimulatedScale = 0.52f / 0.48f;

        /// <summary>Hands exactly at places in the game world (z forwards, in metres), elbows bent: guards, punches, rackets.</summary>
        public static void Exact(PoseSimulator simulator, Vector3 left, Vector3 right, float x, float lift, float walk = 2f)
        {
            simulator.Exact = true;
            float dt = Time.deltaTime;
            simulator.BodyX = Mathf.Clamp(Mathf.MoveTowards(simulator.BodyX, -x / SimulatedScale, dt * walk), -1.75f, 1.75f);
            simulator.Lift = Mathf.MoveTowards(simulator.Lift, lift, dt * 2.5f);
            for (int side = 0; side < 2; side++)
            {
                float shoulderX = -(simulator.BodyX + (side == 0 ? 0.19f : -0.19f)) * SimulatedScale;
                float shoulderY = BodySpace.HipHeight + (0.48f + simulator.Lift) * SimulatedScale;
                Vector3 hand = side == 0 ? left : right;
                var reach = new Vector3(-(hand.x - shoulderX), hand.y - shoulderY, -hand.z) / SimulatedScale;
                if (side == 0) simulator.LeftReach = reach;
                else simulator.RightReach = reach;
            }
        }

        /// <param name="hand">Where each hand should go in the world (z below 0 asks for a straight, punching arm); null to rest it.</param>
        /// <param name="step">Where to stand, world x; null to stay (the body then steps when a hand cannot reach).</param>
        /// <param name="lift">Metres to rise, or to duck when negative.</param>
        /// <param name="leg">The direction of each leg in the simulated body; null for standing.</param>
        /// <param name="home">Where this person stands when nothing else is asked (world x), so two people keep apart.</param>
        public static void Drive(PoseSimulator simulator, Func<int, Vector3?> hand, float? step, float lift, Func<int, Vector3?> leg = null, float? home = null)
        {
            float dt = Time.deltaTime;
            if (step.HasValue) simulator.BodyX = Mathf.MoveTowards(simulator.BodyX, -step.Value / SimulatedScale, dt * 2f);
            simulator.Lift = Mathf.MoveTowards(simulator.Lift, lift, dt * 2.5f);
            bool reaching = false;
            for (int side = 0; side < 2; side++)
            {
                Vector3? target = hand(side);
                Vector3? reach = null;
                if (target.HasValue)
                {
                    reaching = true;
                    // The simulated shoulder in the world: the left one is at body +x, which is world -x.
                    float shoulderX = -(simulator.BodyX + (side == 0 ? 0.19f : -0.19f)) * SimulatedScale;
                    float shoulderY = BodySpace.HipHeight + (0.48f + simulator.Lift) * SimulatedScale;
                    Vector3 d = target.Value - new Vector3(shoulderX, shoulderY, 0f);
                    reach = new Vector3(-d.x, d.y, target.Value.z < -0.01f ? -0.9f : -0.15f);
                    // Steps sideways when the hand cannot reach.
                    if (!step.HasValue && Mathf.Abs(d.x) > 0.55f)
                        simulator.BodyX = Mathf.MoveTowards(simulator.BodyX, simulator.BodyX - Mathf.Sign(d.x) * 0.5f, dt * 1.5f);
                }
                if (side == 0) simulator.LeftReach = reach;
                else simulator.RightReach = reach;
            }
            if (!step.HasValue && !reaching && home.HasValue)
                simulator.BodyX = Mathf.MoveTowards(simulator.BodyX, -home.Value / SimulatedScale, dt * 0.8f);
            simulator.BodyX = Mathf.Clamp(simulator.BodyX, -1.75f, 1.75f);
            if (leg != null)
            {
                simulator.LeftLeg = leg(0);
                simulator.RightLeg = leg(1);
            }
        }
    }
}
