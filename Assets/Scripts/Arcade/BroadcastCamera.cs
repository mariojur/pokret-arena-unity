using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A TV-sport feel for the game camera: a very slow, slight drift, as a camera operator's hands give, put on
    /// only while the camera draws and taken off after, so games that place the camera themselves are not touched.
    /// Kept tiny (well under a degree) so aiming at the screen is not harder.
    /// </summary>
    public sealed class BroadcastCamera : MonoBehaviour
    {
        /// <summary>Largest turn in degrees and the slowest of the drifts in seconds per sway.</summary>
        public float degrees = 0.22f, period = 7f;

        Camera _camera;
        Quaternion _kept;
        bool _applied;
        float _seed;

        public static void On(Camera camera, float degrees = 0.22f)
        {
            if (camera == null) return;
            if (!camera.TryGetComponent(out BroadcastCamera broadcast)) broadcast = camera.gameObject.AddComponent<BroadcastCamera>();
            broadcast.degrees = degrees;
        }

        void OnEnable()
        {
            _camera = GetComponent<Camera>();
            _seed = Random.value * 100f;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            if (_applied) transform.localRotation = _kept;
            _applied = false;
        }

        void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || _applied || Time.timeScale < 0.5f) return;
            float t = Time.unscaledTime / period + _seed;
            // Two slow noises per axis: a lazy sway with a little unevenness, never a regular wobble.
            float pitch = (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f + (Mathf.PerlinNoise(t * 2.7f, 5.1f) - 0.5f) * 0.5f;
            float yaw = (Mathf.PerlinNoise(1.7f, t) - 0.5f) * 2f + (Mathf.PerlinNoise(8.2f, t * 2.3f) - 0.5f) * 0.5f;
            _kept = transform.localRotation;
            transform.localRotation = _kept * Quaternion.Euler(pitch * degrees, yaw * degrees, 0f);
            _applied = true;
        }

        void End(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || !_applied) return;
            transform.localRotation = _kept;
            _applied = false;
        }
    }
}
