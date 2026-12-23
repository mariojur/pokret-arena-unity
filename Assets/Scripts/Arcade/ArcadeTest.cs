#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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
        const float Round = 25f;

        public string scene = "Rez";
        public bool twoPlayers;
        /// <summary>The simulated player just stands: the game must not give many points for that.</summary>
        public bool idle;
        /// <summary>The simulated player raises the hands into guard, holds and lowers them, again and again: no punch may count.</summary>
        public bool guard;
        int _guardPunches, _guardCursor = -1;
        int _errors;
        string _firstError;
        int _draws, _passes, _triangles;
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
                // MediaPipe lists the two people in any order: the game must not notice.
                tracker.TestShuffle = true;
            }
            ArcadeGame.AutoStart = !twoPlayers;
            // Sprint runs three races (two heats and a final), each with its start: it needs longer.
            float round = scene == "Boks" ? 76f : scene == "Tenis" ? 150f : scene == "Kuglanje" ? 150f : scene == "Jetski" ? 150f : scene == "Penjanje" ? 120f : scene == "Sprint" ? 90f : scene == "Skok" ? 50f : scene == "Izbjegni" ? 100f : scene == "Lava" ? 60f : scene == "SkokVis" ? 60f : scene == "Prepone" ? 40f : scene == "Nogomet" ? 150f
                : scene == "Refleksi" ? 60f : scene == "Staza" ? 60f : scene == "Rijeka" ? 60f : scene == "Gadanje" ? 40f : scene == "StolniTenis" ? 40f : scene == "Odbojka" ? 45f : Round;
            if (punches) round = 160f;
            ArcadeGame.RoundOverride = round;
            // A file with 0, 1 or 2 in it runs the test on that graphics level.
            GraphicsLevel.Force(File.Exists("Temp/graphics-level.txt") && int.TryParse(File.ReadAllText("Temp/graphics-level.txt").Trim(), out int level) ? level : -1);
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
            string shown = "";
            PoseCharacter[] characters = null;
            int characterFrames = 0, jerks = 0, offFloor = 0;
            var jumps = new Dictionary<string, int>();
            float biggestStep = 0f, lowestGap = 0f, highestGap = 0f;
            bool roundSeen = false;
            int shownCount = 0;
            int reorders = tracker.People.Reorders, checkedFrames = 0, wrongFrames = 0;
            while ((!game.Finished || (punches && !DrillsDone)) && Time.realtimeSinceStartup - start < round + 20f)
            {
                if (guard) Guard(simulator);
                else if (punches) Drill(simulator);
                else if (idle) { }
                else if (game is IMultiBot multi) multi.Drive(simulators);
                else Drive(simulator, bot);
                _frames++;
#if UNITY_EDITOR
                if (game.Playing)
                {
                    _draws = Mathf.Max(_draws, UnityEditor.UnityStats.drawCalls);
                    _passes = Mathf.Max(_passes, UnityEditor.UnityStats.setPassCalls);
                    _triangles = Mathf.Max(_triangles, UnityEditor.UnityStats.triangles);
                }
#endif
                _seconds += Time.unscaledDeltaTime;
                // Each simulated person must stay the same player: the first one (on the left) player 1.
                if (twoPlayers && tracker.HasPose && tracker.HasSecond && game.Playing)
                {
                    checkedFrames++;
                    float expected0 = -simulator.BodyX * BotDriver.SimulatedScale, expected1 = -extra.BodyX * BotDriver.SimulatedScale;
                    var b0 = BodySpace.Instance; var b1 = BodySpace.Second;
                    // Two people closer than half a metre cannot be told apart by place (the game shows "?" then).
                    if (Mathf.Abs(expected0 - expected1) > 0.5f && (Mathf.Abs(b0.Hips.x - expected0) > Mathf.Abs(b0.Hips.x - expected1) || Mathf.Abs(b1.Hips.x - expected1) > Mathf.Abs(b1.Hips.x - expected0))) wrongFrames++;
                }
                // Slot exchanges count from the round's start (the order is fixed once, as the round begins).
                if (game.Playing && !roundSeen) { roundSeen = true; reorders = tracker.People.Reorders; }
                // The characters copying the players: no jerks, feet on the floor.
                if (game.Playing)
                {
                    characters ??= FindObjectsByType<PoseCharacter>(FindObjectsSortMode.None);
                    foreach (var character in characters)
                    {
                        if (character == null || !character.isActiveAndEnabled) continue;
                        characterFrames++;
                        biggestStep = Mathf.Max(biggestStep, character.BoneStep);
                        if (character.BoneStep > 60f) jerks++;
                        // What the pose itself jumped, before the character's speed limit: shows where it comes from.
                        if (character.BoneWanted > 60f)
                        {
                            jumps.TryGetValue(character.BoneStepName, out int seenJumps);
                            jumps[character.BoneStepName] = seenJumps + 1;
                        }
                        if (Mathf.Abs(character.FloorGap) > 0.08f) offFloor++;
                        lowestGap = Mathf.Min(lowestGap, character.FloorGap);
                        highestGap = Mathf.Max(highestGap, character.FloorGap);
                    }
                }
                float t = Time.realtimeSinceStartup - start;
                if (!shot1 && t > 9f)
                {
                    shot1 = true;
                    shown = Characters(out shownCount);
                    ScreenCapture.CaptureScreenshot($"Screenshots/Arcade_{scene}{(twoPlayers ? "2" : "")}_1.png", 2);
                }
                if (!shot2 && t > 17f)
                {
                    shot2 = true;
                    ScreenCapture.CaptureScreenshot($"Screenshots/Arcade_{scene}{(twoPlayers ? "2" : "")}_2.png");
                    // Alone and moving: this view is the game's picture on its card in the menu.
                    if (!twoPlayers && !idle) SaveCard(scene);
                }
                yield return null;
            }
            // Slot exchanges after the round (allowed there) do not count.
            int reordersAtEnd = tracker.People.Reorders;
            yield return new WaitForSecondsRealtime(1f);
            // A replay of the best moment first: a picture of it, then wait for the results.
            if (Replay.Playing)
            {
                yield return new WaitForSecondsRealtime(2f);
                ScreenCapture.CaptureScreenshot($"Screenshots/Arcade_{scene}{(twoPlayers ? "2" : "")}_replay.png");
                float until = Time.realtimeSinceStartup + 12f;
                while (Replay.Playing && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(0.5f);
            }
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
            if (guard) Check("raising, holding and swaying in guard is not a punch", _guardPunches == 0, $"{_guardPunches} punches in {_guardRaises} guard raises and 20 s of swaying, {BodySpace.Instance.Motion.Rejected} punch-like strokes turned down");
            if (punches)
                for (int d = 0; d < Drills.Length; d++)
                    Check($"{Drills[d].name} recognised", _drillRight[d] >= 8, $"{_drillRight[d]} of 10 right, {_drillSeen[d]} seen as punches");
            if (idle || guard) Check("standing still does not score", !played, bot != null ? Summary(bot) : "no bot");
            // The punch drill throws set punches without defending, so losing that bout says nothing.
            else if (!punches) Check("simulated player plays well", played, bot != null ? Summary(bot) : "no bot");
            if (twoPlayers)
            {
                // The wall game splits the screen itself: its second player has their own lane, camera and score.
                var wall = game as WallGame;
                int players = wall != null ? (wall.TwoPlayers ? 2 : 1) : game.Players;
                Check("two players in the round", players == 2, $"players {players}, scores {game.ScoreOf(0)} : {game.ScoreOf(1)}");
                if (shown.Contains("Player Character") && wall == null) Check("both players on screen", shownCount == 2, shown);
                Check("players keep their identity", wrongFrames <= checkedFrames / 50 && reordersAtEnd == reorders,
                    $"wrong in {wrongFrames} of {checkedFrames} frames, slot exchanges during the round {reordersAtEnd - reorders}, outlier joints held {tracker.People.People[0].Rejected}/{tracker.People.People[1].Rejected}");
            }
            if (characterFrames > 0)
                Check("characters move smoothly", jerks <= characterFrames / 200 && offFloor <= characterFrames / 10,
                    $"biggest bone turn in one frame {biggestStep:0}°, jerks over 60° {jerks}, feet off the floor in {offFloor} of {characterFrames} frames (gap {lowestGap:0.00} to {highestGap:0.00} m); jumps smoothed: {(jumps.Count == 0 ? "none" : string.Join(", ", System.Linq.Enumerable.Select(jumps, j => $"{j.Key} {j.Value}")))}");
            Check("people have their bodies", !shown.Contains("MISSING"), shown.Length > 0 ? shown : "no people in the scene");
            Check("no errors", _errors == 0, _errors == 0 ? "none" : $"{_errors}: {_firstError}");
            float fps = _frames / Mathf.Max(_seconds, 0.01f);
            Check("drawing cost", true, $"level {GraphicsLevel.Name(GraphicsLevel.Level)}: at most {_draws} draw calls, {_passes} material changes, {_triangles / 1000} thousand triangles, textures {Texture.currentTextureMemory / 1048576} MB");
            GraphicsLevel.Force(-1);
            Check("frame rate in the editor", fps > 30f, $"{fps:0} FPS");
            report.AppendLine($"{passed} / {total} OK");
            File.WriteAllText(ResultPath, report.ToString());
            Debug.Log($"[ArcadeTest] {scene}\n{report}");
            simulator.LeftReach = simulator.RightReach = null;
            simulator.BodyX = simulator.Lift = 0f;
            simulator.LeftLeg = simulator.RightLeg = null;
            if (extra != null) Destroy(extra);
            tracker.TestShuffle = false;
            Destroy(gameObject);
        }

        /// <summary>
        /// The scene's people the camera sees now, with where they stand; at least 0.5 m apart to count as two.
        /// A person counts only with a body mesh drawn: a lost mesh in a rebuilt scene leaves just eyes and hair.
        /// </summary>
        static string Characters(out int count)
        {
            var view = Camera.main;
            var parts = new List<string>();
            var seen = new List<Vector3>();
            foreach (var character in FindObjectsByType<PoseCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            {
                bool on = character.gameObject.activeInHierarchy;
                Vector3 at = character.transform.position;
                Vector3 screen = view != null ? view.WorldToViewportPoint(at + Vector3.up) : Vector3.zero;
                int drawn = 0, total = 0, missing = 0;
                foreach (var r in character.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    total++;
                    if (r.sharedMesh == null) missing++;
                    else if (r.enabled && r.isVisible && r.sharedMesh.vertexCount > 3000) drawn++;
                }
                // Split screen: any camera that draws the scene counts.
                bool seenBy = screen.z > 0f && screen.x > 0f && screen.x < 1f && screen.y > 0f && screen.y < 1f;
                foreach (var other in Camera.allCameras)
                {
                    if (seenBy || other == view || other.cullingMask == 0 || other.rect.width < 0.4f) continue;
                    Vector3 s = other.WorldToViewportPoint(at + Vector3.up);
                    seenBy = s.z > 0f && s.x > 0f && s.x < 1f && s.y > 0f && s.y < 1f;
                }
                bool inView = on && drawn > 0 && missing == 0 && seenBy;
                string state = inView ? "in view" : !on ? "" : missing > 0 ? $"{missing} of {total} meshes MISSING" : "NOT DRAWN";
                parts.Add($"{character.name} {(on ? "on" : "off")} at ({at.x:0.00}, {at.z:0.00}) {state}");
                // Only the players count: rivals, dancers and keepers may be in view too.
                if (inView && character.name.StartsWith("Player Character") && seen.TrueForAll(other => Vector3.Distance(other, at) > 0.5f)) seen.Add(at);
            }
            count = seen.Count;
            return string.Join("; ", parts);
        }

        static string Summary(IBotGame bot)
        {
            bot.TestPassed(out string summary);
            return summary;
        }

        string ResultPath => Path.Combine(Application.dataPath, "..", "Temp", $"arcade-test-{scene}{(twoPlayers ? "2" : "")}{(idle ? "Miran" : "")}{(guard ? "Gard" : "")}{(punches ? "Udarci" : "")}.txt");

        float _guardStart = -1f;
        int _guardRaises;

        /// <summary>
        /// The first 35 s: hands from the sides up into guard (high, then low) and down again, about ten times.
        /// Then 20 s of swaying and bobbing in guard. No punch may count (boxing research, 23.12.).
        /// </summary>
        void Guard(PoseSimulator simulator)
        {
            var body = BodySpace.Instance;
            if (body == null) return;
            var motion = body.Motion;
            if (_guardCursor < 0) { _guardCursor = motion.Now; _guardStart = Time.time; }
            while (motion.Next(MoveKind.Punch, ref _guardCursor, out var move))
            {
                _guardPunches++;
                FileLog.Write($"[Test] guard counted as a punch: {(move.side == 0 ? "left" : "right")} {move.punch}, speed {move.speed:0.0}");
            }
            float time = Time.time - _guardStart, t = Mathf.Repeat(time, 3.2f), at = body.Hips.x;
            if (time < 35f)
            {
                if (t < 0.9f)
                {
                    // Hands down by the sides.
                    if (simulator.Exact) _guardRaises++;
                    simulator.Exact = false;
                    simulator.LeftReach = simulator.RightReach = null;
                    return;
                }
                bool low = t > 2.3f;
                float y = low ? 1.3f : 1.6f + Mathf.Sin(Time.time * 7f) * 0.03f, z = low ? 0.28f : 0.2f;
                BotDriver.Exact(simulator, new Vector3(at - 0.13f, y, z), new Vector3(at + 0.13f, y, z), 0f, 0f, 1f);
                return;
            }
            // Swaying side to side and bobbing, gloves up.
            float sway = Mathf.Sin(time * 2.4f) * 0.25f, bob = Mathf.Sin(time * 4.1f) * 0.06f;
            BotDriver.Exact(simulator, new Vector3(at - 0.13f, 1.6f + bob, 0.2f), new Vector3(at + 0.13f, 1.6f + bob, 0.2f), sway, bob - 0.05f, 2f);
        }

        // ---------- Punch recognition: ten of each kind with each hand ----------

        /// <summary>The simulated player throws ten of each punch with each hand, from guard, and the moves seen are compared.</summary>
        public bool punches;
        static readonly (string name, PunchKind kind, int hand)[] Drills =
        {
            ("jab", PunchKind.Straight, 0), ("cross", PunchKind.Straight, 1),
            ("left hook", PunchKind.Hook, 0), ("right hook", PunchKind.Hook, 1),
            ("left uppercut", PunchKind.Uppercut, 0), ("right uppercut", PunchKind.Uppercut, 1),
            ("left body", PunchKind.Body, 0), ("right body", PunchKind.Body, 1),
            ("left body hook", PunchKind.BodyHook, 0), ("right body hook", PunchKind.BodyHook, 1),
        };
        readonly int[] _drillRight = new int[10], _drillSeen = new int[10];
        int _drillCursor = -1, _drill, _drillRep;
        float _drillAt = -1f;
        bool _drillCounted;
        public bool DrillsDone => _drill >= Drills.Length;

        void Drill(PoseSimulator simulator)
        {
            var body = BodySpace.Instance;
            if (body == null || DrillsDone) { if (body != null) Hold(simulator, body.Hips.x); return; }
            var motion = body.Motion;
            if (_drillCursor < 0) { _drillCursor = motion.Now; _drillAt = Time.time + 1f; }
            float at = body.Hips.x;
            var (_, kind, hand) = Drills[_drill];
            while (motion.Next(MoveKind.Punch, ref _drillCursor, out var move))
            {
                if (_drillCounted) continue;
                _drillCounted = true;
                _drillSeen[_drill]++;
                if (move.punch == kind && move.side == hand) _drillRight[_drill]++;
                else FileLog.Write($"[Test] {Drills[_drill].name} seen as {(move.side == 0 ? "left" : "right")} {move.punch}");
            }
            // One punch every 1.4 s: 0.6 s still in guard, the punch, the way back, and guard again.
            float t = Time.time - _drillAt;
            if (t < 0f) { Hold(simulator, at); return; }
            if (t > 1.4f)
            {
                _drillAt = Time.time;
                _drillCounted = false;
                if (++_drillRep >= 10) { _drillRep = 0; _drill++; }
                Hold(simulator, at);
                return;
            }
            float s = hand == 0 ? -1f : 1f;
            Vector3 guard = new Vector3(at + s * 0.13f, 1.6f, 0.2f), other = new Vector3(at - s * 0.13f, 1.6f, 0.2f);
            Vector3 fist = guard;
            float p = t - 0.6f;
            if (p > 0f)
            {
                Vector3 end, dip = guard;
                float go = 0.12f;
                switch (kind)
                {
                    case PunchKind.Straight: end = new Vector3(at + s * 0.1f, 1.62f, 0.66f); break;
                    case PunchKind.Body: end = new Vector3(at + s * 0.1f, 1.28f, 0.6f); break;
                    case PunchKind.Hook: end = new Vector3(at - s * 0.2f, 1.58f, 0.4f); go = 0.14f; break;
                    case PunchKind.BodyHook: end = new Vector3(at - s * 0.2f, 1.26f, 0.38f); dip = new Vector3(at + s * 0.2f, 1.3f, 0.25f); go = 0.14f; break;
                    default: end = new Vector3(at + s * 0.04f, 1.66f, 0.36f); dip = new Vector3(at + s * 0.1f, 1.26f, 0.26f); go = 0.13f; break;
                }
                // A drop first (uppercut, body hook), then the punch, a short stay, and back.
                float drop = dip == guard ? 0f : 0.22f;
                if (p < drop) fist = Vector3.Lerp(guard, dip, p / drop);
                else if (p < drop + 0.08f) fist = dip;
                else if (p < drop + 0.08f + go) fist = Vector3.Lerp(dip, end, (p - drop - 0.08f) / go);
                else if (p < drop + 0.2f + go) fist = end;
                else fist = Vector3.Lerp(end, guard, Mathf.Clamp01((p - drop - 0.2f - go) / 0.3f));
                if (drop == 0f) fist = p < go ? Vector3.Lerp(guard, end, p / go) : p < go + 0.1f ? end : Vector3.Lerp(end, guard, Mathf.Clamp01((p - go - 0.1f) / 0.3f));
            }
            BotDriver.Exact(simulator, hand == 0 ? fist : other, hand == 0 ? other : fist, 0f, kind is PunchKind.Body or PunchKind.BodyHook or PunchKind.Uppercut && p > 0f && p < 0.6f ? -0.08f : 0f, 1f);
        }

        static void Hold(PoseSimulator simulator, float at) =>
            BotDriver.Exact(simulator, new Vector3(at - 0.13f, 1.6f, 0.2f), new Vector3(at + 0.13f, 1.6f, 0.2f), 0f, 0f, 1f);

        static void Drive(PoseSimulator simulator, IBotGame bot)
        {
            if (bot == null) return;
            var legs = bot as IBotLegs;
            BotDriver.Drive(simulator, bot.BotHand, bot.BotStep(), bot.BotLift(), legs != null ? legs.BotLeg : null);
        }

        /// <summary>
        /// Draws the game's camera, without the screen's panels, into the picture on the game's card in the menu
        /// (Resources/Arcade/Cards/&lt;art&gt;.png); the menu uses it in place of the drawn icon.
        /// </summary>
        static void SaveCard(string scene)
        {
#if UNITY_EDITOR
            int index = GameCatalog.Find(scene);
            var view = Camera.main;
            if (index < 0 || view == null) return;
            var texture = new RenderTexture(640, 400, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var old = view.targetTexture;
            view.targetTexture = texture;
            view.Render();
            view.targetTexture = old;
            var was = RenderTexture.active;
            RenderTexture.active = texture;
            var picture = new Texture2D(640, 400, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 640, 400), 0, 0);
            picture.Apply();
            RenderTexture.active = was;
            texture.Release();
            System.IO.Directory.CreateDirectory("Assets/Resources/Arcade/Cards");
            System.IO.File.WriteAllBytes($"Assets/Resources/Arcade/Cards/{GameCatalog.Games[index].art}.png", picture.EncodeToPNG());
            Object.Destroy(picture);
            FileLog.Write($"[Test] card picture for {scene} saved");
#endif
        }
    }
}
#endif
