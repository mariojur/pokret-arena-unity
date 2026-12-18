#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokretArena.Pose
{
    /// <summary>
    /// Editor test of what went wrong on the iPhone: glitches while the orientation is remembered, the tracking or the
    /// camera stopping, scene loads, nobody in front of the camera, and the search button. With a test picture of a person,
    /// or with the real camera for the camera checks (<see cref="useCamera"/>).
    /// </summary>
    public sealed class TrackerRobustnessTest : MonoBehaviour
    {
        public bool useCamera;
        public static string ResultFile(bool camera) => Path.Combine(Application.dataPath, "..", "Temp", camera ? "camera-test.txt" : "robustness-test.txt");

        readonly StringBuilder _report = new StringBuilder();
        int _passed, _total;
        PoseTracker Tracker => PoseTracker.Instance;

        void Awake() => DontDestroyOnLoad(gameObject);

        IEnumerator Start()
        {
            yield return useCamera ? CameraChecks() : PictureChecks();
            string summary = $"{_passed} / {_total} OK";
            _report.AppendLine(summary);
            File.WriteAllText(ResultFile(useCamera), _report.ToString());
            Debug.Log("[RobustnessTest] " + summary);
            Destroy(gameObject);
        }

        void Check(string name, bool ok, string detail = "")
        {
            _total++;
            if (ok) _passed++;
            string line = $"{(ok ? "OK  " : "FAIL")} {name}{(detail.Length > 0 ? " - " + detail : "")}";
            _report.AppendLine(line);
            Debug.Log("[RobustnessTest] " + line);
        }

        IEnumerator WaitFor(Func<bool> condition, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        /// <summary>Waits and tells whether the tracking keeps answering with a trusted pose.</summary>
        IEnumerator Tracks(float seconds, Action<bool, int> done)
        {
            yield return WaitFor(() => Tracker.Stable, seconds);
            int start = Tracker.ResultId;
            yield return new WaitForSecondsRealtime(1f);
            done(Tracker.Stable && Tracker.ResultId - start >= 3, Tracker.ResultId - start);
        }

        IEnumerator PictureChecks()
        {
            var person = PoseTracker.LoadPicture(Path.Combine(Application.dataPath, "..", "Temp", "pose-test.png"));
            var empty = new Texture2D(person.width, person.height, TextureFormat.RGBA32, false);
            var grey = new Color32[person.width * person.height];
            for (int i = 0; i < grey.Length; i++) grey[i] = new Color32(150, 155, 160, 255);
            empty.SetPixels32(grey);
            empty.Apply();

            // 1. The person is found and the way is remembered.
            Tracker.SetTestImage(person, 0);
            Tracker.ForgetOrientation();
            yield return WaitFor(() => Tracker.OrientationLocked && Tracker.Stable, 15f);
            int locked = Tracker.Orientation;
            Check("person found and orientation remembered", Tracker.OrientationLocked && Tracker.Stable, $"orientation {locked}");

            // 2. A short glitch where the person seems upside down must not turn the remembered picture.
            Tracker.SetTestImage(person, 2);
            float glitchEnd = Time.realtimeSinceStartup + 2f;
            bool turned = false, searched = false;
            while (Time.realtimeSinceStartup < glitchEnd)
            {
                turned |= Tracker.Orientation != locked;
                searched |= Tracker.Searching;
                yield return null;
            }
            Tracker.SetTestImage(person, 0);
            bool tracks = false;
            int answers = 0;
            yield return Tracks(4f, (ok, n) => { tracks = ok; answers = n; });
            Check("2 s upside-down glitch keeps the remembered orientation", !turned && !searched && Tracker.Orientation == locked && tracks,
                $"turned {turned}, searched {searched}, answers in 1 s after: {answers}");

            // 3. The tracking stops answering: it is restarted.
            int restarts = Tracker.TrackingRestarts;
            Tracker.TestHoldResults = true;
            yield return new WaitForSecondsRealtime(3.5f);
            bool poseDropped = !Tracker.HasPose;
            Tracker.TestHoldResults = false;
            yield return Tracks(5f, (ok, n) => { tracks = ok; answers = n; });
            Check("tracking that stops answering is restarted and tracks again",
                Tracker.TrackingRestarts > restarts && poseDropped && tracks && Tracker.Orientation == locked,
                $"restarts {Tracker.TrackingRestarts - restarts}, old pose dropped {poseDropped}, answers in 1 s after: {answers}");

            // 4. No pictures for 3 s, as during a heavy scene load.
            Tracker.TestHoldFrames = true;
            yield return new WaitForSecondsRealtime(3f);
            Tracker.TestHoldFrames = false;
            yield return Tracks(4f, (ok, n) => { tracks = ok; answers = n; });
            Check("3 s without pictures: tracking goes on, no search", tracks && !Tracker.Searching && Tracker.Orientation == locked,
                $"answers in 1 s after: {answers}");

            // 5. Scene loads keep the tracking going.
            foreach (string scene in new[] { "Penali", "MainMenu" })
            {
                SceneManager.LoadScene(scene);
                yield return new WaitForSecondsRealtime(2f);
                yield return Tracks(5f, (ok, n) => { tracks = ok; answers = n; });
                Check($"after loading {scene} the tracking goes on", tracks && Tracker.Orientation == locked && PoseTracker.Instance != null,
                    $"answers in 1 s: {answers}, trackers: {FindObjectsByType<PoseTracker>(FindObjectsSortMode.None).Length}");
            }

            // 6. Nobody for 7 s: a search starts after 5 s and ends when the person is back.
            Tracker.SetTestImage(empty, 0);
            yield return WaitFor(() => Tracker.Searching, 8f);
            bool started = Tracker.Searching;
            yield return new WaitForSecondsRealtime(2f);
            Tracker.SetTestImage(person, 0);
            yield return WaitFor(() => Tracker.Stable && !Tracker.Searching, 12f);
            yield return Tracks(4f, (ok, n) => { tracks = ok; answers = n; });
            Check("nobody for a while: search starts, ends when the person is back", started && tracks && !Tracker.Searching && Tracker.Orientation == locked,
                $"search started {started}, orientation {Tracker.Orientation}, tracks {tracks}, answers {answers}, searching {Tracker.Searching}");

            // 7. The OKRENI SLIKU button: the person is found again from a picture delivered turned.
            Tracker.SetTestImage(person, 5);
            Tracker.ForgetOrientation();
            yield return WaitFor(() => Tracker.OrientationLocked && Tracker.Stable, 15f);
            yield return Tracks(4f, (ok, n) => { tracks = ok; answers = n; });
            Check("button search finds a picture delivered turned and flipped", Tracker.OrientationLocked && tracks, $"orientation {Tracker.Orientation}");

            Destroy(empty);
        }

        IEnumerator CameraChecks()
        {
            yield return WaitFor(() => Tracker.CameraFps > 0, 15f);
            _report.AppendLine($"cameras: {string.Join(", ", Tracker.AvailableChoices)}, using {Tracker.CameraName}");
            for (int i = 1; i <= 2; i++)
            {
                Tracker.NextCamera();
                yield return new WaitForSecondsRealtime(1f);
                float before = Tracker.CameraFps;
                yield return WaitFor(() => Tracker.Status != "Pokrećem kameru…", 12f);
                yield return new WaitForSecondsRealtime(2f);
                Check($"camera switch {i} gives pictures", Tracker.Status != "Pokrećem kameru…" && !Tracker.Status.StartsWith("Kamera"),
                    $"camera {Tracker.CameraName}, choice {Tracker.Choice}, status {Tracker.Status}, fps {Tracker.CameraFps:0}");
            }

            int restarts = Tracker.CameraRestarts;
            Tracker.TestHoldFrames = true;
            yield return new WaitForSecondsRealtime(3.5f);
            Tracker.TestHoldFrames = false;
            yield return new WaitForSecondsRealtime(4f);
            Check("camera without pictures is restarted", Tracker.CameraRestarts > restarts && !Tracker.Status.StartsWith("Kamera"),
                $"restarts {Tracker.CameraRestarts - restarts}, status {Tracker.Status}");
        }
    }
}
#endif
