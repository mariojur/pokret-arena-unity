#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Editor test of "1 NA 1" (Mario's log of 22.12.: the round started for one player the moment the second was
    /// first seen). Player 1 joins; player 2 stands there without joining for 8 s: the round must not start. Then
    /// player 2 raises both hands: the round starts for two. Result: Temp/arcade-test-Cekanje.txt.
    /// </summary>
    public sealed class JoinTest : MonoBehaviour
    {
        void Awake() => DontDestroyOnLoad(gameObject);

        static readonly Vector3 Up = new Vector3(0.15f, 1f, 0f), UpRight = new Vector3(-0.15f, 1f, 0f);

        IEnumerator Start()
        {
            var report = new StringBuilder();
            int passed = 0, total = 0;
            void Check(string name, bool ok, string detail)
            {
                total++;
                if (ok) passed++;
                report.AppendLine($"{(ok ? "OK  " : "FAIL")} {name} - {detail}");
            }
            string path = Path.Combine(Application.dataPath, "..", "Temp", "arcade-test-Cekanje.txt");
            var tracker = PoseTracker.Instance;
            var first = tracker != null ? tracker.GetComponent<PoseSimulator>() : null;
            if (first == null)
            {
                File.WriteAllText(path, "FAIL no simulated player\n");
                Destroy(gameObject);
                yield break;
            }
            var mode = Session.Current;
            Session.SetMode(Session.Mode.Versus);
            ArcadeGame.AutoStart = false;
            ArcadeGame.RoundOverride = 15f;
            first.BodyX = 0.7f;
            first.Exact = false;
            first.LeftReach = first.RightReach = null;
            SceneManager.LoadScene("Rez");
            yield return new WaitForSecondsRealtime(2f);
            var game = FindAnyObjectByType<ArcadeGame>();

            // Player 1 joins alone.
            first.LeftReach = Up; first.RightReach = UpRight;
            yield return new WaitForSecondsRealtime(1.5f);
            first.LeftReach = first.RightReach = null;
            Check("player 1 joined", game.Joined(0) || game.Joined(1), "both hands up 1.5 s");
            yield return new WaitForSecondsRealtime(2f);
            Check("alone, the round does not start", !game.Playing, "not started");

            // Player 2 comes and just stands there.
            var second = tracker.gameObject.AddComponent<PoseSimulator>();
            second.second = true;
            second.BodyX = -0.7f;
            yield return new WaitForSecondsRealtime(8f);
            Check("player 2 seen but not joined: still waiting", !game.Playing, $"two seen {tracker.HasSecond}");

            // Player 2 joins: the round starts for two.
            second.LeftReach = Up; second.RightReach = UpRight;
            yield return new WaitForSecondsRealtime(1.5f);
            second.LeftReach = second.RightReach = null;
            float wait = 0f;
            while (!game.Playing && wait < 10f) { wait += Time.unscaledDeltaTime; yield return null; }
            Check("both joined: the round starts for two", game.Playing && game.Players == 2, $"playing {game.Playing}, players {game.Players}");

            File.WriteAllText(path, report + $"{passed} / {total} OK\n");
            Destroy(second);
            Session.SetMode(mode);
            ArcadeGame.RoundOverride = null;
            Destroy(gameObject);
        }
    }
}
#endif
