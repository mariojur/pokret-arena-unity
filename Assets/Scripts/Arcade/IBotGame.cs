using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>A game that can tell a simulated player what to do, for the editor tests and demos.</summary>
    public interface IBotGame
    {
        /// <summary>Where the player's left (0) or right (1) hand should go, in the world; null to rest it.</summary>
        Vector3? BotHand(int side);
        /// <summary>Where the player should stand, world x; null to stay.</summary>
        float? BotStep();
        /// <summary>Metres to rise (jump) or, when negative, to duck.</summary>
        float BotLift();
        bool TestPassed(out string summary);
    }
}
