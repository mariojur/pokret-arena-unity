#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Editor test of the two-player tracking with two simulated people, given to the tracker in a random order:
    /// player 1 is the one on the left; a glitching wrist is held back; two people who walk past each other keep their
    /// slots during a round and are put back in order after it; a person leaving is noticed; player 2 moves up when
    /// player 1 leaves. Result in Temp/people-test.txt.
    /// </summary>
    public sealed class PeopleTest : MonoBehaviour
    {
        readonly StringBuilder _report = new StringBuilder();
        int _passed, _total;

        void Check(string name, bool ok, string detail)
        {
            _total++;
            if (ok) _passed++;
            _report.AppendLine($"{(ok ? "OK  " : "FAIL")} {name} - {detail}");
        }

        static float X(PeopleTracker.Person p) => p.Hips.x;

        IEnumerator Start()
        {
            var tracker = PoseTracker.Instance;
            var a = tracker != null ? tracker.GetComponent<PoseSimulator>() : null;
            if (a == null)
            {
                File.WriteAllText(Path, "FAIL no simulated player: turn on 'Test: simulirani igrač' and press Play again\n");
                Destroy(gameObject);
                yield break;
            }
            var b = tracker.gameObject.AddComponent<PoseSimulator>();
            b.second = true;
            var people = tracker.People.People;
            tracker.TestShuffle = true;
            tracker.AllowReorder = true;
            a.BodyX = 0.7f;   // the player's left: player 1
            b.BodyX = -0.7f;
            yield return new WaitForSecondsRealtime(1.5f);
            Check("two people seen", tracker.HasPose && tracker.HasSecond, $"player 1 {tracker.HasPose}, player 2 {tracker.HasSecond}");
            Check("player 1 is on the left", X(people[0]) > X(people[1]), $"hips at {X(people[0]):0.00} and {X(people[1]):0.00} of the picture (the camera sees a mirror)");
            Check("bones measured", people[0].Calibrated && people[1].Calibrated, $"{people[0].Calibrated}/{people[1].Calibrated}");

            // A glitch: the left wrist jumps far from the arm for two pictures.
            int before = people[0].Rejected;
            Vector2 wrist = tracker.Picture[15];
            a.GlitchFrames = 2;
            yield return new WaitForSecondsRealtime(0.15f);
            float jump = Vector2.Distance(wrist, tracker.Picture[15]);
            Check("glitching wrist held back", people[0].Rejected > before && jump < 0.05f, $"held {people[0].Rejected - before} joints, wrist moved {jump:0.000} of the picture");
            yield return new WaitForSecondsRealtime(0.3f);

            // Walking past each other during a round: the slots stay with the people, also while one hides the other.
            tracker.AllowReorder = false;
            int reorders = tracker.People.Reorders;
            float t = 0f;
            bool doubted = false;
            while (t < 3f)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / 3f);
                a.BodyX = Mathf.Lerp(0.7f, -0.7f, k);
                b.BodyX = Mathf.Lerp(-0.7f, 0.7f, k);
                // Close together, MediaPipe finds only one of them.
                b.enabled = Mathf.Abs(a.BodyX - b.BodyX) > 0.25f;
                doubted |= tracker.People.Ambiguous;
                yield return null;
            }
            b.enabled = true;
            yield return new WaitForSecondsRealtime(0.8f);
            Check("slots kept while crossing", X(people[0]) < X(people[1]) && tracker.People.Reorders == reorders,
                $"player 1 now at {X(people[0]):0.00}, player 2 at {X(people[1]):0.00}, reorders {tracker.People.Reorders - reorders}");

            Check("not sure while crossing, sure again after", doubted && !tracker.People.Ambiguous, $"doubted {doubted}, now {tracker.People.Ambiguous}");

            // After the round: put back in order, player 1 on the left.
            tracker.AllowReorder = true;
            yield return new WaitForSecondsRealtime(2f);
            Check("put back in order after the round", X(people[0]) > X(people[1]) && tracker.People.Reorders == reorders + 1,
                $"player 1 at {X(people[0]):0.00}, player 2 at {X(people[1]):0.00}, reorders {tracker.People.Reorders - reorders}");

            // Player 2 leaves. The simulator more on the player's left (larger BodyX) is player 1.
            var inSlot0 = a.BodyX > b.BodyX ? a : b;
            var inSlot1 = inSlot0 == a ? b : a;
            // The simulator that feeds the tracker must stay; the other one is the one that can leave.
            inSlot0.second = false;
            inSlot1.second = true;
            yield return new WaitForSecondsRealtime(0.3f);
            inSlot1.enabled = false;
            yield return new WaitForSecondsRealtime(2.5f);
            Check("player 2 leaving is noticed", tracker.HasPose && !tracker.HasSecond && !people[1].Active, $"player 1 {tracker.HasPose}, player 2 {tracker.HasSecond}");

            // Player 2 comes back, then player 1 leaves: player 2 moves up to player 1.
            inSlot1.enabled = true;
            yield return new WaitForSecondsRealtime(1.5f);
            Check("player 2 comes back", tracker.HasSecond, $"{tracker.HasSecond}");
            float stayX = X(people[1]);
            inSlot0.second = true;
            inSlot1.second = false;
            yield return null;
            inSlot0.enabled = false;
            yield return new WaitForSecondsRealtime(3f);
            Check("player 2 moves up when player 1 leaves", tracker.HasPose && !tracker.HasSecond && Mathf.Abs(X(people[0]) - stayX) < 0.05f,
                $"player 1 at {X(people[0]):0.00} (player 2 was at {stayX:0.00}), player 2 seen {tracker.HasSecond}");

            _report.AppendLine($"{_passed} / {_total} OK");
            File.WriteAllText(Path, _report.ToString());
            Debug.Log("[PeopleTest]\n" + _report);
            tracker.TestShuffle = false;
            // The tracker's own simulator goes back to being the one player, in the middle.
            a.enabled = true;
            a.second = false;
            a.BodyX = 0f;
            Destroy(b);
            Destroy(gameObject);
        }

        static string Path => System.IO.Path.Combine(Application.dataPath, "..", "Temp", "people-test.txt");
    }
}
#endif
