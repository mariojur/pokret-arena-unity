#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokretArena.Game
{
    /// <summary>
    /// Editor test of the whole chain camera picture → tracking → keeper: a rendered person who raises the right hand,
    /// steps left and right and jumps is played to the tracker as video, and the keeper in Penali must follow.
    /// </summary>
    public sealed class KeeperMotionTest : MonoBehaviour
    {
        const float RecordSeconds = TestMotion.Duration * 3f;
        public static string ResultFile => Path.Combine(Application.dataPath, "..", "Temp", "keeper-test.txt");

        struct Sample
        {
            public float t, x, lift, handAboveHead;
        }

        readonly List<Sample> _samples = new List<Sample>();
        bool _recording;
        KeeperRig _keeper;
        Transform _hand, _head;
        Vector3 _home;
        readonly HashSet<string> _shots = new HashSet<string>();

        void Awake() => DontDestroyOnLoad(gameObject);

        IEnumerator Start()
        {
            var tracker = PoseTracker.Instance;
            var files = Directory.GetFiles(Path.Combine(Application.dataPath, "..", "Temp", "pose-video"), "*.png").OrderBy(f => f).ToArray();
            var frames = files.Select(PoseTracker.LoadPicture).ToArray();
            tracker.SetTestVideo(frames, TestMotion.Fps);
            tracker.ForgetOrientation();
            SceneManager.LoadScene("Penali");
            yield return null;
            yield return null;
            _keeper = FindAnyObjectByType<KeeperRig>();
            var animator = _keeper.GetComponent<Animator>();
            _hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _home = _keeper.transform.position;

            float start = Time.realtimeSinceStartup;
            while (!_keeper.Calibrated && Time.realtimeSinceStartup - start < 20f) yield return null;
            bool calibrated = _keeper.Calibrated;
            // The start screen finishes after the right hand; then a little more time so the game is running.
            yield return new WaitForSecondsRealtime(3f);
            _recording = true;
            yield return new WaitForSecondsRealtime(RecordSeconds);
            _recording = false;

            var report = new StringBuilder();
            report.AppendLine($"calibrated: {calibrated}, left-right exchanged: {tracker.SwapSides}, orientation {tracker.Orientation}, samples {_samples.Count}, tracking {tracker.TrackingFps:0} FPS");
            int passed = 0, total = 0;
            void Check(string name, bool ok, string detail)
            {
                total++;
                if (ok) passed++;
                report.AppendLine($"{(ok ? "OK  " : "FAIL")} {name} - {detail}");
            }

            // Steps: the keeper's x follows the person's x, with some delay.
            float bestCorrelation = -2f, bestLag = 0f, slope = 0f;
            for (float lag = 0f; lag <= 0.6f; lag += 0.05f)
            {
                var pairs = _samples.Where(s => Mathf.Repeat(s.t - lag, TestMotion.Duration) is float u && u >= 2f && u < 4f)
                    .Select(s => (expected: TestMotion.X(s.t - lag), actual: s.x)).ToList();
                if (pairs.Count < 10) continue;
                float c = Correlation(pairs, out float m);
                if (c > bestCorrelation)
                {
                    bestCorrelation = c;
                    bestLag = lag;
                    slope = m;
                }
            }
            Check("keeper steps with the player, same direction", bestCorrelation > 0.8f && slope > 1f,
                $"correlation {bestCorrelation:0.00}, delay {bestLag * 1000:0} ms, keeper metres per player metre {slope:0.0}");

            float jump = _samples.Where(s => InWindow(s.t - bestLag, 4.3f, 4.9f)).Select(s => s.lift).DefaultIfEmpty(0f).Max();
            float falseJump = _samples.Where(s => InWindow(s.t - bestLag, 0.3f, 4.0f)).Select(s => s.lift).DefaultIfEmpty(0f).Max();
            Check("keeper jumps when the player jumps, not otherwise", jump > 0.25f && falseJump < 0.1f, $"jump {jump:0.00} m, highest lift without a jump {falseJump:0.00} m");

            float handUp = Fraction(_samples.Where(s => InWindow(s.t - bestLag, 1.3f, 1.75f)), s => s.handAboveHead > 0.05f);
            float handDown = Fraction(_samples.Where(s => InWindow(s.t - bestLag, 0.2f, 0.8f)), s => s.handAboveHead > 0.05f);
            Check("keeper raises the right hand with the player", handUp > 0.7f && handDown < 0.2f, $"right hand above head {handUp:P0} of the time while raised, {handDown:P0} while down");

            report.AppendLine($"{passed} / {total} OK");
            File.WriteAllText(ResultFile, report.ToString());
            Debug.Log("[KeeperMotionTest]\n" + report);
            Destroy(gameObject);
        }

        static bool InWindow(float t, float from, float to)
        {
            float u = Mathf.Repeat(t, TestMotion.Duration);
            return u >= from && u < to;
        }

        static float Fraction(IEnumerable<Sample> samples, System.Func<Sample, bool> test)
        {
            var list = samples.ToList();
            return list.Count == 0 ? 0f : list.Count(test) / (float)list.Count;
        }

        static float Correlation(List<(float expected, float actual)> pairs, out float slope)
        {
            float mx = pairs.Average(p => p.expected), my = pairs.Average(p => p.actual);
            float sxy = pairs.Sum(p => (p.expected - mx) * (p.actual - my));
            float sxx = pairs.Sum(p => (p.expected - mx) * (p.expected - mx));
            float syy = pairs.Sum(p => (p.actual - my) * (p.actual - my));
            slope = sxx > 0f ? sxy / sxx : 0f;
            return sxx > 0f && syy > 0f ? sxy / Mathf.Sqrt(sxx * syy) : 0f;
        }

        void LateUpdate()
        {
            if (!_recording || _keeper == null) return;
            float t = PoseTracker.Instance.TestVideoTime;
            Vector3 offset = _keeper.transform.position - _home;
            _samples.Add(new Sample
            {
                t = t,
                // The keeper's left is +x, like the person's.
                x = offset.x,
                lift = offset.y,
                handAboveHead = _hand.position.y - _head.position.y,
            });

            // Pictures of the moments that matter: the hand up, the step to the right and the left, the jump.
            float u = Mathf.Repeat(t, TestMotion.Duration);
            foreach (var (name, at) in new[] { ("ruka", 1.85f), ("korak_lijevo", 2.75f), ("korak_desno", 3.75f), ("skok", 4.75f) })
                if (u >= at && u < at + 0.1f && _shots.Add(name))
                {
                    Directory.CreateDirectory("Screenshots");
                    ScreenCapture.CaptureScreenshot($"Screenshots/Golman_{name}.png");
                }
        }
    }
}
#endif
