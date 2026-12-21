using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>A short moment in slow motion for a knock-out or a finish; time always comes back, also when the scene is left.</summary>
    public sealed class SlowMotion : MonoBehaviour
    {
        static SlowMotion _current;
        float _until, _speed;

        /// <summary>Time runs at <paramref name="speed"/> for so many real seconds, then eases back.</summary>
        public static void Play(float seconds = 0.9f, float speed = 0.3f)
        {
            if (_current == null) _current = new GameObject("Slow Motion").AddComponent<SlowMotion>();
            _current._until = Time.unscaledTime + seconds;
            _current._speed = speed;
        }

        void Update()
        {
            float left = _until - Time.unscaledTime;
            if (left <= 0f) { Destroy(gameObject); return; }
            Time.timeScale = Mathf.Lerp(1f, _speed, Mathf.Clamp01(left / 0.35f));
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            if (_current == this) _current = null;
        }
    }
}
