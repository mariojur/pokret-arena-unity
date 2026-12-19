using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// Plays a recording from <see cref="PoseRecorder"/> into the tracker, in the editor with the simulated player,
    /// so the games can be watched and tuned on a real player's movement. Loops at the end.
    /// </summary>
    public sealed class PoseReplay : MonoBehaviour
    {
        List<float[]> _frames;
        int _index;
        float _clock, _offset;
        readonly Vector3[] _body = new Vector3[PoseTracker.LandmarkCount];
        readonly Vector2[] _picture = new Vector2[PoseTracker.LandmarkCount];
        readonly float[] _visibility = new float[PoseTracker.LandmarkCount];

        public string File { get; private set; }
        public float Length => _frames == null || _frames.Count == 0 ? 0f : _frames[_frames.Count - 1][0] - _frames[0][0];
        public float Position => _clock;

        public static PoseReplay Play(string path, float from = 0f)
        {
            var tracker = PoseTracker.Instance;
            if (tracker == null) return null;
            foreach (var simulator in tracker.GetComponents<PoseSimulator>()) simulator.enabled = false;
            var replay = tracker.GetComponent<PoseReplay>() ?? tracker.gameObject.AddComponent<PoseReplay>();
            replay._frames = PoseRecorder.Load(path);
            replay.File = path;
            replay._index = 0;
            replay._clock = from;
            replay._offset = replay._frames.Count > 0 ? replay._frames[0][0] : 0f;
            PoseRecorder.On = false;
            Debug.Log($"[PoseReplay] {replay._frames.Count} frames ({replay.Length:0} s) from {path}");
            return replay;
        }

        void Update()
        {
            var tracker = PoseTracker.Instance;
            if (tracker == null || _frames == null || _frames.Count == 0) return;
            _clock += Time.deltaTime;
            if (_clock > Length)
            {
                _clock = 0f;
                _index = 0;
            }
            int before = _index;
            while (_index + 1 < _frames.Count && _frames[_index + 1][0] - _offset <= _clock) _index++;
            if (_index == before && before != 0) return;

            var frame = _frames[_index];
            for (int i = 0, k = 5; i < PoseTracker.LandmarkCount; i++, k += 6)
            {
                _picture[i] = new Vector2(frame[k], frame[k + 1]);
                _body[i] = new Vector3(frame[k + 2], frame[k + 3], frame[k + 4]);
                _visibility[i] = frame[4] > 0.5f ? frame[k + 5] : 0f;
            }
            tracker.TestAspect = frame[1];
            // Recorded values are already as the games get them: no further mirroring.
            tracker.Inject(_body, _picture, _visibility, raw: false);
        }

        void OnDestroy() => PoseRecorder.On = true;
    }
}
