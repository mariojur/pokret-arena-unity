using UnityEngine;

namespace PokretArena.UI
{
    /// <summary>A button that the hand cursor presses only after a longer hold, for settings that should not change by accident.</summary>
    public sealed class SlowPress : MonoBehaviour
    {
        public float seconds = 2.2f;
    }
}
