using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>One Euro filter: smooths strongly while a joint is still and barely while it moves fast.</summary>
    public struct OneEuroFilter
    {
        const float DerivativeCutoff = 1f;

        Vector3 _value, _speed;
        bool _started;

        public Vector3 Filter(Vector3 sample, float dt, float minCutoff, float beta)
        {
            if (!_started || dt <= 0f)
            {
                _started = true;
                _value = sample;
                _speed = Vector3.zero;
                return _value;
            }

            _speed = Vector3.Lerp(_speed, (sample - _value) / dt, Alpha(DerivativeCutoff, dt));
            _value = Vector3.Lerp(_value, sample, Alpha(minCutoff + beta * _speed.magnitude, dt));
            return _value;
        }

        static float Alpha(float cutoff, float dt)
        {
            float tau = 1f / (2f * Mathf.PI * cutoff);
            return dt / (dt + tau);
        }
    }
}
