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
    /// Editor test of one arcade game with the simulated player: the game's own bot moves the simulated body,
    /// a short round is played, and the result, frame rate and errors go to Temp/arcade-test-[scene].txt.
    /// Pictures of the game go to Screenshots/ (there is no camera picture in them).
    /// </summary>
    public sealed class ArcadeTest : MonoBehaviour
    {
        /// <summary>World metres per metre of the simulated body (see <see cref="PoseSimulator"/> and <see cref="BodySpace"/>).</summary>
        const float SimulatedScale = 0.52f / 0.48f;
        const float Round = 25f;

        public string scene = "Rez";
        public bool twoPlayers;
        /// <summary>The simulated player just stands: the game must not give many points for that.</summary>
        public bool idle;
        int _errors;
        string _firstError;
        float _frames, _seconds;

        void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Application.logMessageReceived += OnLog;
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            ArcadeGame.AutoStart = false;
            ArcadeGame.RoundOverride = null;
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            if (message.Contains("WebSocket")) return;
            _errors++;
            if (_firstError == null) _firstError = message + "\n" + stack;
        }

        IEnumerator Start()
        {
            var report = new StringBuilder();
            var tracker = PoseTracker.Instance;
            var simulator = tracker != null ? tracker.GetComponent<PoseSimulator>() : null;
            if (simulator == null)
            {
                File.WriteAllText(ResultPath, "FAIL no simulated player: turn on 'Test: simulirani igrač' and press Play again\n");
                Destroy(gameObject);
                yield break;
            }
            var simulators = new[] { simulator };
            PoseSimulator extra = null;
            if (twoPlayers)
            {
                extra = tracker.gameObject.AddComponent<PoseSimulator>();
                extra.second = true;
                extra.BodyX = -0.7f;
                simulator.BodyX = 0.7f;
                simulators = new[] { simulator, extra };
            }
            ArcadeGame.AutoStart = !twoPlayers;
            ArcadeGame.RoundOverride = Round;
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;
            // Two people must be seen before the round starts, or it starts as a game for one.
            if (twoPlayers)
            {
                for (int i = 0; i < 30; i++) yield return null;
                ArcadeGame.AutoStart = true;
            }
            var game = FindAnyObjectByType<ArcadeGame>();
            var bot = game as IBotGame;
            Directory.CreateDirectory("Screenshots");

            float start = Time.realtimeSinceStartup;
            bool shot1 = false, shot2 = false;
            while (!game.Finished && Time.realtimeSinceStartup - start < Round + 20f)
            {
                if (idle) { }
                else if (game is IMultiBot multi) multi.Drive(simulators);
                else Drive(simulator, bot);
                _frames++;
                _seconds += Time.unscaledDeltaTime;
                float t = Time.realtimeSinceStartup - start;
                if (!shot1 && t > 9f)
                {
                    shot1 = true;
                    ScreenCapture.CaptureScreenshot($"Screenshots/Arcade_{scene}{(twoPlayers ? "2" : "")}_1.png");
                }
                if (!shot2 && t > 17f)
                {
                    shot2 = true;
                    ScreenCapture.CaptureScreenshot($"Screenshots/Arcade_{scene}{(twoPlayers ? "2" : "")}_2.png");
                }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(1f);
            ScreenCapture.CaptureScreenshot($"Screenshots/Arcade_{scene}{(twoPlayers ? "2" : "")}_results.png");
            yield return null;

            int passed = 0, total = 0;
            void Check(string name, bool ok, string detail)
            {
                total++;
                if (ok) passed++;
                report.AppendLine($"{(ok ? "OK  " : "FAIL")} {name} - {detail}");
            }
            Check("round finished", game.Finished, $"score {game.FinalScore}");
            bool played = bot != null && bot.TestPassed(out string summary);
            if (idle) Check("standing still does not score", !played, bot != null ? Summary(bot) : "no bot");
            else Check("simulated player plays well", played, bot != null ? Summary(bot) : "no bot");
            Check("no errors", _errors == 0, _errors == 0 ? "none" : $"{_errors}: {_firstError}");
            float fps = _frames / Mathf.Max(_seconds, 0.01f);
            Check("frame rate in the editor", fps > 30f, $"{fps:0} FPS");
            report.AppendLine($"{passed} / {total} OK");
            File.WriteAllText(ResultPath, report.ToString());
            Debug.Log($"[ArcadeTest] {scene}\n{report}");
            simulator.LeftReach = simulator.RightReach = null;
            simulator.BodyX = simulator.Lift = 0f;
            simulator.LeftLeg = simulator.RightLeg = null;
            if (extra != null) Destroy(extra);
            Destroy(gameObject);
        }

        static string Summary(IBotGame bot)
        {
            bot.TestPassed(out string summary);
            return summary;
        }

        string ResultPath => Path.Combine(Application.dataPath, "..", "Temp", $"arcade-test-{scene}{(twoPlayers ? "2" : "")}{(idle ? "Miran" : "")}.txt");

        static void Drive(PoseSimulator simulator, IBotGame bot)
        {
            if (bot == null) return;
            float dt = Time.deltaTime;
            float? step = bot.BotStep();
            if (step.HasValue) simulator.BodyX = Mathf.MoveTowards(simulator.BodyX, -step.Value / SimulatedScale, dt * 2f);
            simulator.Lift = Mathf.MoveTowards(simulator.Lift, bot.BotLift(), dt * 2.5f);
            for (int side = 0; side < 2; side++)
            {
                Vector3? target = bot.BotHand(side);
                Vector3? reach = null;
                if (target.HasValue)
                {
                    // The simulated shoulder in the world: the left one is at body +x, which is world -x.
                    float shoulderX = -(simulator.BodyX + (side == 0 ? 0.19f : -0.19f)) * SimulatedScale;
                    float shoulderY = BodySpace.HipHeight + (0.48f + simulator.Lift) * SimulatedScale;
                    Vector3 d = target.Value - new Vector3(shoulderX, shoulderY, 0f);
                    reach = new Vector3(-d.x, d.y, target.Value.z < -0.01f ? -0.9f : -0.15f);
                    // Steps sideways when the hand cannot reach.
                    if (!step.HasValue && Mathf.Abs(d.x) > 0.55f)
                        simulator.BodyX = Mathf.MoveTowards(simulator.BodyX, simulator.BodyX - Mathf.Sign(d.x) * 0.5f, dt * 1.5f);
                }
                if (side == 0) simulator.LeftReach = reach;
                else simulator.RightReach = reach;
            }
            simulator.BodyX = Mathf.Clamp(simulator.BodyX, -1.2f, 1.2f);
            if (bot is IBotLegs legs)
            {
                simulator.LeftLeg = legs.BotLeg(0);
                simulator.RightLeg = legs.BotLeg(1);
            }
        }
    }
}
#endif
