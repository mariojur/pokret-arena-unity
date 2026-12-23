#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Editor test of the body gestures with the simulated player, once with a normal and once with a mirror-image camera:
    /// both hands up start the round, raising only the right hand fixes left and right, the right hand then shows on the
    /// player's right, both hands held up open the pause menu, and closing the open hand presses NASTAVI.
    /// Result in Temp/gesture-test.txt, pictures in Screenshots/.
    /// </summary>
    public sealed class GestureTest : MonoBehaviour
    {
        static readonly Vector3 Up = new Vector3(0f, 1f, 0f), RightUp = new Vector3(-0.25f, 1f, 0f), LeftUp = new Vector3(0.25f, 1f, 0f);
        int _errors;
        string _firstError;
        readonly StringBuilder _report = new StringBuilder();
        int _passed, _checks;

        void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Application.logMessageReceived += OnLog;
        }

        void OnDestroy() => Application.logMessageReceived -= OnLog;

        void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception || message.Contains("WebSocket")) return;
            _errors++;
            if (_firstError == null) _firstError = message;
        }

        void Check(bool ok, string what)
        {
            _checks++;
            if (ok) _passed++;
            _report.AppendLine($"{(ok ? "OK  " : "FAIL")} {what}");
        }

        /// <summary>The menu pointer from a pose in the picture: right hand only, and a small move goes far (Mario 23.12.).</summary>
        void PointerChecks()
        {
            // A player facing the camera, torso 0.2 of the picture high: right shoulder (12) at x 0.45, left (11) at 0.55.
            var p = new Vector2[33];
            var seen = new float[33];
            for (int i = 0; i < 33; i++) seen[i] = 1f;
            p[11] = new Vector2(0.55f, 0.4f); p[12] = new Vector2(0.45f, 0.4f);
            p[23] = new Vector2(0.53f, 0.6f); p[24] = new Vector2(0.47f, 0.6f);
            p[15] = new Vector2(0.56f, 0.62f); p[16] = new Vector2(0.44f, 0.62f);
            Check(HandCursor.Point(p, seen, 1f) == null, "hands down: no pointer");
            p[15] = new Vector2(0.6f, 0.3f);
            Check(HandCursor.Point(p, seen, 1f) == null, "only the left hand raised: no pointer");
            p[16] = new Vector2(0.39f, 0.39f);
            var mid = HandCursor.Point(p, seen, 1f);
            Check(mid.HasValue && Mathf.Abs(mid.Value.x - 0.5f) < 0.1f && Mathf.Abs(mid.Value.y - 0.5f) < 0.15f, $"right hand beside the shoulder: pointer in the middle ({mid})");
            // A move of a quarter torso (about 12 cm) to the player's right (smaller picture x) and up.
            p[16] = new Vector2(0.34f, 0.34f);
            var moved = HandCursor.Point(p, seen, 1f);
            Check(mid.HasValue && moved.HasValue && moved.Value.x - mid.Value.x > 0.3f && moved.Value.y - mid.Value.y > 0.3f,
                $"12 cm to the right and up moves the pointer over 30 % of the screen right and up ({mid} to {moved})");
            var fast = HandCursor.Point(p, seen, 1.65f);
            Check(fast.HasValue && fast.Value.x - 0.5f > (moved.Value.x - 0.5f) * 1.5f, $"setting NAJBRŽE moves it further ({fast})");
        }

        IEnumerator Start()
        {
            var tracker = PoseTracker.Instance;
            var simulator = tracker != null ? tracker.GetComponent<PoseSimulator>() : null;
            if (simulator == null)
            {
                File.WriteAllText("Temp/gesture-test.txt", "FAIL no simulated player\n");
                Destroy(gameObject);
                yield break;
            }
            Directory.CreateDirectory("Screenshots");
            ArcadeGame.AutoStart = false;
            foreach (bool mirrored in new[] { true, false })
            {
                _report.AppendLine($"-- camera {(mirrored ? "mirror image" : "normal")}");
                tracker.TestMirrorCamera = mirrored;
                tracker.ForgetOrientation();
                tracker.SetSwapSides(false);
                Arms(simulator, null, null);
                SceneManager.LoadScene("Rez");
                yield return new WaitForSeconds(2.5f);
                var game = FindFirstObjectByType<ArcadeGame>();
                Check(game != null && !game.Playing, "waits on the start card");

                Arms(simulator, Up, Up);
                yield return new WaitForSeconds(1.6f);
                Check(game.CheckingSides, "both hands up for 1 s: asks for the right hand");
                if (mirrored) ScreenCapture.CaptureScreenshot("Screenshots/Gesture_right_hand.png");
                Arms(simulator, null, null);
                yield return new WaitForSeconds(0.5f);
                Arms(simulator, null, RightUp);
                yield return new WaitForSeconds(0.8f);
                Check(!game.CheckingSides && game.Playing, "right hand up: sides checked, round starts");
                Check(tracker.SwapSides == mirrored, $"left-right exchanged = {tracker.SwapSides} (should be {mirrored})");
                yield return new WaitForSeconds(0.6f);
                var body = BodySpace.Instance;
                Check(body.Hand(1).y > body.Head.y && body.Hand(1).x > body.Shoulders.x && body.Hand(0).y < body.Shoulders.y,
                    $"right hand up shows as the player's right hand on the right (right {body.Hand(1)}, left {body.Hand(0)})");
                Arms(simulator, LeftUp, null);
                yield return new WaitForSeconds(0.6f);
                Check(body.Hand(0).y > body.Head.y && body.Hand(0).x < body.Shoulders.x, $"left hand up shows on the left ({body.Hand(0)})");

                Arms(simulator, null, null);
                yield return new WaitForSeconds(3.2f);
                Arms(simulator, Up, Up);
                yield return new WaitForSeconds(1.2f);
                Check(!game.InPauseMenu, "hands up for 1.2 s: not yet paused");
                yield return new WaitForSeconds(1.2f);
                Check(game.InPauseMenu, "hands up for 2.4 s: pause menu open");
                if (mirrored) ScreenCapture.CaptureScreenshot("Screenshots/Gesture_pause.png");
                Arms(simulator, null, null);

                // Point at NASTAVI with an open hand, then close it.
                var cursor = HandCursor.Instance;
                var hand = HandPose.Instance;
                var resume = FindButton("NASTAVI");
                Check(resume != null && cursor != null && hand != null, "pause menu has NASTAVI, the pointer and the hand reader");
                if (resume != null && cursor != null && hand != null)
                {
                    var corners = new Vector3[4];
                    ((RectTransform)resume.transform).GetWorldCorners(corners);
                    var centre = (corners[0] + corners[2]) * 0.5f;
                    cursor.SimulatedPoint = new Vector2(centre.x / Screen.width, centre.y / Screen.height);
                    // A fist left over from the game does nothing.
                    hand.TestState = HandPose.State.Fist;
                    yield return new WaitForSeconds(0.6f);
                    Check(game.InPauseMenu && !cursor.Armed, "closed hand from before: presses nothing");
                    hand.TestState = HandPose.State.Open;
                    var at = cursor.SimulatedPoint.Value;
                    cursor.SimulatedPoint = at + new Vector2(0.1f, 0f);
                    yield return new WaitForSeconds(0.3f);
                    cursor.SimulatedPoint = at;
                    // Longer than the old hold: holding must not press any more.
                    yield return new WaitForSeconds(2.6f);
                    Check(game.InPauseMenu && cursor.Armed, "open hand held on the button for 2.6 s: not pressed");
                    hand.TestState = HandPose.State.Fist;
                    yield return new WaitForSeconds(0.25f);
                    Check(!game.InPauseMenu, "hand closed: NASTAVI pressed, game goes on");
                    hand.TestState = null;
                    cursor.SimulatedPoint = null;
                }
            }
            // Recording and replay: record the simulated player waving, save, load, play it back.
            int before = PoseRecorder.FrameCount;
            for (int i = 0; i < 60; i++)
            {
                Arms(simulator, i % 20 < 10 ? Up : null, null);
                yield return null;
                yield return null;
                PoseRecorder.Add(tracker);
            }
            PoseRecorder.Save();
            var frames = PoseRecorder.FilePath != null ? PoseRecorder.Load(PoseRecorder.FilePath) : null;
            Check(frames != null && frames.Count >= 60 && frames.Count <= before + 60, $"recording saved and read back ({frames?.Count} frames, {PoseRecorder.FilePath})");
            if (frames != null && frames.Count > 0)
            {
                var replay = PoseReplay.Play(PoseRecorder.FilePath);
                yield return new WaitForSeconds(1.5f);
                Check(BodySpace.Instance.Visible && replay != null && replay.Position > 1f, "replay drives the body");
                Destroy(replay);
                File.Delete(PoseRecorder.FilePath);
                simulator.enabled = true;
            }
            Arms(simulator, null, null);
            tracker.TestMirrorCamera = false;
            tracker.ForgetOrientation();
            tracker.SetSwapSides(false);
            Check(HandPose.Classify(FistPoints) == HandPose.State.Fist && HandPose.Classify(OpenPoints) == HandPose.State.Open, "hand shapes: fist and open hand told apart");
            PointerChecks();
            Check(_errors == 0, $"no errors{(_firstError != null ? " - " + _firstError : "")}");
            _report.AppendLine($"{_passed} / {_checks} OK");
            File.WriteAllText("Temp/gesture-test.txt", _report.ToString());
            Debug.Log("[GestureTest]\n" + _report);
            Destroy(gameObject);
        }

        static void Arms(PoseSimulator simulator, Vector3? left, Vector3? right)
        {
            simulator.LeftReach = left;
            simulator.RightReach = right;
        }

        static Button FindButton(string label)
        {
            foreach (var text in FindObjectsByType<Text>(FindObjectsSortMode.None))
                if (text.text == label && text.isActiveAndEnabled) return text.GetComponentInParent<Button>();
            return null;
        }

        // A hand seen palm on: wrist at the bottom, knuckles above, finger tips far above (open) or folded back (fist).
        static Vector2 OpenPoints(int i) => Shape(i, 2.0f);
        static Vector2 FistPoints(int i) => Shape(i, 1.05f);
        static Vector2 Shape(int i, float reach)
        {
            if (i == 0) return new Vector2(0.5f, 0.9f);
            if (i < 5) return new Vector2(0.3f, 0.7f - i * 0.03f);
            int finger = (i - 5) / 4, joint = (i - 5) % 4;
            float x = 0.38f + finger * 0.08f, knuckle = 0.5f;
            float distance = 0.4f * (joint == 0 ? 1f : Mathf.Lerp(1f, reach, joint / 3f));
            return new Vector2(x, 0.9f - distance) + new Vector2(0f, 0f) * knuckle;
        }
    }
}
#endif
