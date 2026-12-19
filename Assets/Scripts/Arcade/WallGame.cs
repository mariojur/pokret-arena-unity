using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Zid ide: walls of glowing blocks come towards the player with a body-shaped hole. The player takes the pose
    /// to fit through. Body parts that fit light up green. One or two players: with two, the screen splits and
    /// each player has their own wall and score.
    /// </summary>
    public sealed class WallGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float WallWidth = 2.6f, WallHeight = 2.5f, Cell = 0.1f, StartZ = 14f, JudgeZ = 0.15f, Margin = 0.08f;
        static readonly Vector3 SecondLane = new Vector3(40f, 0f, 0f);
        static readonly int[] KeyJoints = { 13, 14, 15, 16, 25, 26, 27, 28 };
        static readonly Color[] PlayerColors = { Neon.Cyan, Neon.Magenta };

        sealed class Lane
        {
            public int index;
            public Vector3 origin;
            public BodySpace body;
            public NeonAvatar avatar;
            public float centre;
            public Transform wall;
            public Vector3[] target;
            public WallShape shape;
            public float z, speed, bestFit, waitUntil;
            public bool judged, active;
            public int score, walls, perfect;
            public float fitSum;
            public Text scoreLabel, verdict, shapeName;
            public Image fitBar, fitBack;
            public float verdictAge = 9f;
        }

        protected override string Title => "ZID IDE";
        protected override string HowTo =>
            "Zid s rupom u obliku tijela ide prema tebi.\nNamjesti ruke i noge kao rupa – zeleni dijelovi tijela pašu.\nIgraju 1 ili 2 igrača: stanite jedan pored drugoga.";
        protected override Color Accent => Neon.Lime;
        protected override int People => 2;

        readonly Lane[] _lanes = { new Lane { index = 0 }, new Lane { index = 1, origin = SecondLane } };
        ArcadeStage _secondStage;
        Material _block, _edge;
        bool _two;
        int _shapeIndex = -1;
        readonly List<WallShape> _order = new List<WallShape>();

        public int Walls => _lanes[0].walls + (_two ? _lanes[1].walls : 0);
        public float AverageFit => Walls == 0 ? 0f : (_lanes[0].fitSum + (_two ? _lanes[1].fitSum : 0f)) / Walls;
        public bool TwoPlayers => _two;

        protected override void Build()
        {
            _block = Neon.Glow(new Color(0.16f, 0.07f, 0.42f), 1f);
            _edge = Neon.Glow(Neon.Lime, 3f);
            BodySpace.EnsureSecond();
            Avatar.colourBones = true;
            Avatar.bodyColor = PlayerColors[0];
            _lanes[0].avatar = Avatar;
            _lanes[0].body = Body;

            _secondStage = ArcadeStage.Build(Theme, new GameObject("Second Camera", typeof(Camera)).GetComponent<Camera>(), SecondLane, false);
            _secondStage.gameObject.SetActive(false);
            _secondStage.View.gameObject.SetActive(false);
            var second = new GameObject("Player 2").AddComponent<NeonAvatar>();
            second.colourBones = true;
            second.bodyColor = PlayerColors[1];
            second.handColors = new[] { Neon.Magenta, Neon.Orange };
            second.source = BodySpace.Second;
            _lanes[1].avatar = second;
            _lanes[1].body = BodySpace.Second;
            second.gameObject.SetActive(false);

            foreach (var lane in _lanes) BuildLaneScreen(lane);
        }

        void BuildLaneScreen(Lane lane)
        {
            var root = ScreenRoot;
            var color = PlayerColors[lane.index];
            lane.scoreLabel = UiKit.Label(root, "", 56, color, TextAnchor.UpperLeft);
            lane.verdict = UiKit.Label(root, "", 96, Color.white);
            lane.shapeName = UiKit.Label(root, "", 44, Color.white);
            lane.fitBack = UiKit.Panel(root, "Fit", new Color(0f, 0f, 0f, 0.55f));
            lane.fitBar = UiKit.Panel(lane.fitBack.transform, "Bar", Neon.Lime);
            lane.verdict.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            PlaceLaneScreen(lane, false);
        }

        void PlaceLaneScreen(Lane lane, bool split)
        {
            // In one player mode the first lane uses the whole screen.
            float centre = split ? (lane.index == 0 ? -480f : 480f) : 0f;
            UiKit.Place(lane.scoreLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(centre, -40f), new Vector2(640f, 70f));
            lane.scoreLabel.alignment = TextAnchor.UpperCenter;
            UiKit.Place(lane.verdict.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(centre, 120f), new Vector2(900f, 140f));
            UiKit.Place(lane.shapeName.rectTransform, new Vector2(0.5f, 1f), new Vector2(centre, split ? -110f : -170f), new Vector2(900f, 60f));
            UiKit.Place(lane.fitBack.rectTransform, new Vector2(0.5f, 0f), new Vector2(centre, 40f), new Vector2(split ? 600f : 800f, 34f));
            var bar = lane.fitBar.rectTransform;
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(0f, 1f);
            bar.pivot = new Vector2(0f, 0.5f);
            bar.offsetMin = new Vector2(4f, 4f);
            bar.offsetMax = new Vector2(4f, -4f);
            bool show = lane.index == 0 || split;
            lane.scoreLabel.gameObject.SetActive(show && split);
            lane.verdict.gameObject.SetActive(show);
            lane.shapeName.gameObject.SetActive(show);
            lane.fitBack.gameObject.SetActive(show);
        }

        protected override void OnRoundStart()
        {
            var tracker = PoseTracker.Instance;
            _two = tracker != null && tracker.HasSecond && BodySpace.Second != null && BodySpace.Second.Visible;
            SetSplit(_two);
            _order.Clear();
            _shapeIndex = -1;
            foreach (var lane in _lanes)
            {
                lane.score = lane.walls = lane.perfect = 0;
                lane.fitSum = 0f;
                lane.active = lane.index == 0 || _two;
                if (lane.wall != null) Destroy(lane.wall.gameObject);
                lane.wall = null;
                lane.waitUntil = 0.5f;
                lane.verdict.text = "";
                lane.scoreLabel.text = $"IGRAČ {lane.index + 1}: 0";
            }
            FileLog.Write($"[Wall] Round with {(_two ? 2 : 1)} player(s)");
        }

        void SetSplit(bool split)
        {
            Stage.View.rect = split ? new Rect(0f, 0f, 0.5f, 1f) : new Rect(0f, 0f, 1f, 1f);
            _secondStage.gameObject.SetActive(split);
            _secondStage.View.gameObject.SetActive(split);
            _secondStage.View.rect = new Rect(0.5f, 0f, 0.5f, 1f);
            _lanes[1].avatar.gameObject.SetActive(split);
            ShowScorePanel(!split);
            foreach (var lane in _lanes) PlaceLaneScreen(lane, split);
        }

        WallShape NextShape(int wallNumber)
        {
            // Both players get the same shapes in the same order.
            while (_order.Count <= wallNumber)
            {
                var shape = WallShape.All[Random.Range(0, WallShape.All.Length)];
                if (_order.Count > 0 && _order[_order.Count - 1].name == shape.name) continue;
                // The first walls are the easy ones.
                if (_order.Count < 2 && (shape.name == "RODA" || shape.name == "NAGIB" || shape.name == "ČUČANJ")) continue;
                _order.Add(shape);
            }
            return _order[wallNumber];
        }

        protected override void OnAnyFrame(float dt)
        {
            AssignPlayers();
            foreach (var lane in _lanes)
            {
                if (lane.body == null) continue;
                // The figure stays in the middle of its wall: the hole follows the player, not the camera.
                if (lane.body.Visible) lane.centre = Mathf.Lerp(lane.centre, lane.body.Hips.x, 1f - Mathf.Exp(-dt / 0.8f));
                if (lane.avatar != null)
                {
                    lane.avatar.source = lane.body;
                    lane.avatar.offset = lane.origin - new Vector3(lane.centre, 0f, 0f);
                }
                lane.verdictAge += dt;
                var c = lane.verdict.color;
                c.a = Mathf.Clamp01(1.4f - lane.verdictAge);
                lane.verdict.color = c;
                lane.verdict.transform.localScale = Vector3.one * Mathf.Lerp(1.3f, 1f, Mathf.Clamp01(lane.verdictAge * 6f));
            }
        }

        /// <summary>The person more to the left plays the left half of the screen.</summary>
        void AssignPlayers()
        {
            var first = BodySpace.Instance;
            var second = BodySpace.Second;
            if (first == null || second == null || !_two) return;
            if (!first.Visible || !second.Visible) return;
            bool firstLeft = first.Hips.x <= second.Hips.x;
            var left = firstLeft ? first : second;
            if (_lanes[0].body != left)
            {
                _lanes[0].body = left;
                _lanes[1].body = firstLeft ? second : first;
                (_lanes[0].centre, _lanes[1].centre) = (_lanes[0].body.Hips.x, _lanes[1].body.Hips.x);
            }
        }

        protected override void OnPlay(float dt)
        {
            float progress = Mathf.Clamp01(PlayTime / RoundSeconds);
            foreach (var lane in _lanes)
            {
                if (!lane.active) continue;
                if (lane.wall == null)
                {
                    if (PlayTime >= lane.waitUntil) SpawnWall(lane, progress);
                    continue;
                }
                lane.z -= lane.speed * dt;
                lane.wall.position = lane.origin + new Vector3(0f, 0f, lane.z);
                float fit = Fit(lane, true);
                lane.fitBar.rectTransform.sizeDelta = new Vector2((lane.fitBack.rectTransform.rect.width - 8f) * fit, 0f);
                lane.fitBar.color = fit >= 0.8f ? Neon.Lime : fit >= 0.6f ? Neon.Yellow : Neon.Orange;
                if (lane.z < 2.5f) lane.bestFit = Mathf.Max(lane.bestFit, fit);
                if (!lane.judged && lane.z <= JudgeZ) Judge(lane);
                if (lane.z < -3.5f)
                {
                    Destroy(lane.wall.gameObject);
                    lane.wall = null;
                    lane.waitUntil = PlayTime + 0.6f;
                    ColourBones(lane, null);
                }
            }
        }

        void SpawnWall(Lane lane, float progress)
        {
            lane.shape = NextShape(lane.walls);
            lane.target = lane.shape.Joints();
            lane.wall = BuildWall(lane.target).transform;
            lane.z = StartZ;
            lane.wall.position = lane.origin + new Vector3(0f, 0f, lane.z);
            lane.speed = StartZ / Mathf.Lerp(6.5f, 4.2f, progress);
            lane.judged = false;
            lane.bestFit = 0f;
            lane.shapeName.text = lane.shape.name;
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.5f, 0.7f);
        }

        /// <summary>A wall of blocks with the shape left out; the blocks around the hole glow.</summary>
        GameObject BuildWall(Vector3[] target)
        {
            int columns = Mathf.RoundToInt(WallWidth / Cell), rows = Mathf.RoundToInt(WallHeight / Cell);
            var inHole = new bool[columns, rows];
            for (int x = 0; x < columns; x++)
                for (int y = 0; y < rows; y++)
                {
                    var p = new Vector2((x + 0.5f) * Cell - WallWidth * 0.5f, (y + 0.5f) * Cell);
                    inHole[x, y] = WallShape.Outside(target, p) < Margin;
                }

            var cube = Neon.Cube;
            var cubeVertices = cube.vertices;
            var cubeNormals = cube.normals;
            var cubeTriangles = cube.triangles;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var plain = new List<int>();
            var edge = new List<int>();
            for (int x = 0; x < columns; x++)
                for (int y = 0; y < rows; y++)
                {
                    if (inHole[x, y]) continue;
                    bool border = false;
                    for (int dx = -1; dx <= 1 && !border; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx >= 0 && ny >= 0 && nx < columns && ny < rows && inHole[nx, ny]) { border = true; break; }
                        }
                    var centre = new Vector3((x + 0.5f) * Cell - WallWidth * 0.5f, (y + 0.5f) * Cell, 0f);
                    var size = new Vector3(Cell * 0.9f, Cell * 0.9f, border ? 0.2f : 0.14f);
                    int start = vertices.Count;
                    for (int i = 0; i < cubeVertices.Length; i++)
                    {
                        vertices.Add(centre + Vector3.Scale(cubeVertices[i], size));
                        normals.Add(cubeNormals[i]);
                    }
                    var list = border ? edge : plain;
                    foreach (int t in cubeTriangles) list.Add(start + t);
                }
            var mesh = new Mesh { name = "Wall", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(plain, 0);
            mesh.SetTriangles(edge, 1);
            mesh.RecalculateBounds();
            var go = Neon.Shape("Wall", mesh, _block, transform);
            go.GetComponent<MeshRenderer>().sharedMaterials = new[] { _block, _edge };
            return go;
        }

        /// <summary>
        /// How well the player fits the hole, 0..1: half for body points inside the shape,
        /// half for hands, elbows, knees and feet near where the shape has them.
        /// </summary>
        float Fit(Lane lane, bool colour)
        {
            var body = lane.body;
            if (body == null || !body.Visible || lane.target == null) return 0f;
            Vector3 shift = new Vector3(-lane.centre, 0f, 0f);
            int inside = 0, samples = 0;
            bool near = lane.z < 6f;
            for (int i = 0; i < NeonAvatar.BoneCount; i++)
            {
                var (from, to) = NeonAvatar.Bone(i);
                Vector3 a = body.Joint(from) + shift, b = body.Joint(to) + shift;
                int boneInside = 0;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = Vector3.Lerp(a, b, 0.15f + 0.35f * k);
                    samples++;
                    if (WallShape.Outside(lane.target, p) < Margin + 0.04f)
                    {
                        inside++;
                        boneInside++;
                    }
                }
                if (colour) lane.avatar.SetBoneColor(i, !near ? PlayerColors[lane.index] : boneInside == 3 ? Neon.Lime : boneInside >= 2 ? Neon.Yellow : Neon.Red, near ? 2.6f : 2.2f);
            }
            float insideShare = inside / (float)samples;

            // Each limb end may be either of the player's two (the camera can swap left and right).
            float covered = 0f;
            for (int pair = 0; pair < KeyJoints.Length; pair += 2)
            {
                int l = KeyJoints[pair], r = KeyJoints[pair + 1];
                Vector3 pl = body.Joint(l) + shift, pr = body.Joint(r) + shift;
                if (l == 15) { pl = body.Hand(0) + shift; pr = body.Hand(1) + shift; }
                float straight = Close(pl, lane.target[l]) + Close(pr, lane.target[r]);
                float crossed = Close(pr, lane.target[l]) + Close(pl, lane.target[r]);
                covered += Mathf.Max(straight, crossed);
            }
            float coverage = covered / KeyJoints.Length;
            return Mathf.Clamp01(insideShare * 0.5f + coverage * 0.5f);
        }

        static float Close(Vector3 player, Vector3 target) => Mathf.Clamp01(1f - (Vector2.Distance(player, target) - 0.12f) / 0.2f);

        void Judge(Lane lane)
        {
            lane.judged = true;
            lane.walls++;
            float fit = Mathf.Max(lane.bestFit * 0.95f, Fit(lane, false));
            lane.fitSum += fit;
            int points;
            string text;
            Color color;
            if (fit >= 0.8f) { points = 100; text = "SAVRŠENO!"; color = Neon.Lime; lane.perfect++; }
            else if (fit >= 0.62f) { points = 60; text = "DOBRO!"; color = Neon.Yellow; }
            else if (fit >= 0.45f) { points = 25; text = "TIJESNO"; color = Neon.Orange; }
            else { points = 0; text = "BUM!"; color = Neon.Red; }
            lane.score += points;
            lane.verdict.text = points > 0 ? $"{text} +{points}" : text;
            lane.verdict.color = color;
            lane.verdictAge = 0f;
            Vector3 chest = lane.origin + new Vector3(0f, 1.3f, 0.3f);
            if (points > 0)
            {
                AddPoints(points);
                ArcadeSfx.Play(fit >= 0.8f ? ArcadeSfx.Combo : ArcadeSfx.Pop, 0.7f);
                Burst(chest, color, 40, 3f);
                (lane.index == 0 ? Stage : _secondStage).Flash(0.8f);
            }
            else
            {
                ArcadeSfx.Play(ArcadeSfx.Thud, 1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
                Burst(chest, Neon.Red, 70, 4f, 0.12f);
                if (!_two) FlashScreen(Neon.Red, 0.4f);
                Shake(0.1f);
            }
            lane.scoreLabel.text = $"IGRAČ {lane.index + 1}: {lane.score}";
            FileLog.Write($"[Wall] Player {lane.index + 1} wall {lane.walls} {lane.shape.name}: fit {fit:0.00}");
        }

        void ColourBones(Lane lane, Color? color)
        {
            if (lane.avatar == null) return;
            for (int i = 0; i < NeonAvatar.BoneCount; i++) lane.avatar.SetBoneColor(i, color ?? PlayerColors[lane.index]);
        }

        protected override void OnRoundEnd()
        {
            foreach (var lane in _lanes)
            {
                if (lane.wall != null) Destroy(lane.wall.gameObject);
                lane.wall = null;
                ColourBones(lane, null);
                lane.shapeName.text = "";
                lane.fitBar.rectTransform.sizeDelta = Vector2.zero;
            }
        }

        protected override string ResultText(bool record, int best)
        {
            if (!_two) return null;
            int a = _lanes[0].score, b = _lanes[1].score;
            string winner = a == b ? "Neriješeno!" : a > b ? "Pobjednik: IGRAČ 1!" : "Pobjednik: IGRAČ 2!";
            return $"{a} : {b}|{winner}";
        }

        // Simulated players for the editor test.
        public Vector3? BotHand(int side) => null;
        public float? BotStep() => null;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int person = 0; person < simulators.Length; person++)
            {
                var simulator = simulators[person];
                var body = person == 0 ? BodySpace.Instance : BodySpace.Second;
                Lane lane = _lanes[0].body == body ? _lanes[0] : _lanes[1];
                if (lane.target == null || lane.wall == null || lane.z > 9f)
                {
                    simulator.LeftReach = simulator.RightReach = simulator.LeftLeg = simulator.RightLeg = null;
                    simulator.Lift = 0f;
                    continue;
                }
                var t = lane.target;
                // The world's +x is the player's right, the body's +x their left.
                simulator.LeftReach = BodyDirection(t[15] - t[11]);
                simulator.RightReach = BodyDirection(t[16] - t[12]);
                simulator.LeftLeg = BodyDirection(t[27] - t[23]);
                simulator.RightLeg = BodyDirection(t[28] - t[24]);
                float hips = (t[23].y + t[24].y) * 0.5f;
                simulator.Lift = Mathf.Min(0f, (hips - BodySpace.HipHeight) / (0.52f / 0.48f));
            }
        }

        static Vector3 BodyDirection(Vector3 world) => new Vector3(-world.x, world.y, -0.05f);

        public bool TestPassed(out string summary)
        {
            summary = $"players {(_two ? 2 : 1)}, walls {Walls}, average fit {AverageFit:0.00}, scores {_lanes[0].score}" + (_two ? $" : {_lanes[1].score}" : "");
            return Walls >= (_two ? 6 : 3) && AverageFit >= 0.6f;
        }
    }

    /// <summary>A game that drives several simulated people at once.</summary>
    public interface IMultiBot
    {
        void Drive(PoseSimulator[] simulators);
    }
}
