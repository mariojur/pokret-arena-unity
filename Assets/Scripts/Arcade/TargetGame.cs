using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Gađanje meta: throw balls at targets with a real throwing move: lift a hand, then throw it forward fast.
    /// While the hand is up a ring shows where the ball will go; where the hand is against the shoulder aims it.
    /// Round targets with rings (the gold middle is the most), targets that slide, stacks of cans to knock over and
    /// balloons that float up. For two: shared targets, each player's balls in their colour.
    /// Alone, a rival shooter stands at the next stand and throws at the same targets: who hits a target first
    /// takes it, and the one with more points wins. Better rivals throw faster and miss less; targets get smaller.
    /// </summary>
    public sealed class TargetGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float Plane = 8f, Gain = 4f, Cooldown = 0.45f, BallTime = 0.5f;

        enum Kind { Board, Slider, Cans, Balloon }

        sealed class Target
        {
            public Kind kind;
            public Transform t;
            public float radius, speed, life, phase;
            public Vector3 home;
            public bool hit;
        }

        sealed class Ball
        {
            public Transform t;
            public Vector3 from, to;
            public float time;
            public int player;
        }

        protected override string Title => "GAĐANJE META";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override bool HandsUpWanted => true;
        protected override string HowTo =>
            "Digni ruku, nacilja (krug pokazuje kamo), pa je brzo baci naprijed!\nSredina mete vrijedi najviše; obori limenke, pogodi balone.\nU dvoje gađate iste mete, svatko svojim bojama.";
        protected override Color Accent => Look.Yellow;
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;
        protected override Color[] HandColors => new[] { new Color(1f, 0.8f, 0.55f), new Color(1f, 0.8f, 0.55f) };
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Beach);
        protected override string RivalLine => $"{Rivals.Name("Gadanje", false)}  ·  {Rivals.Line("Gadanje")}";

        /// <summary>The rival is "player" 2 for balls and hits.</summary>
        const int RivalSide = 2;
        static readonly Vector3 RivalAt = new Vector3(2.15f, 0f, 0.4f);
        PoseCharacter _rivalPerson;
        readonly Puppet _puppet = new Puppet();
        float _rivalNext, _rivalSwing = -1f, _skill;
        int _rivalScore;
        Target _rivalTarget;
        Text _rivalText;
        string _rivalNote = "";
        bool Rival => PlayerCount < 2;

        readonly List<Target> _targets = new List<Target>();
        readonly List<Ball> _balls = new List<Ball>();
        readonly Transform[] _aims = new Transform[2];
        readonly float[,] _ready = new float[2, 2];
        readonly bool[,] _raised = new bool[2, 2];
        readonly Vector3[,] _aimed = new Vector3[2, 2];
        readonly int[] _throws = new int[3], _hitsBy = new int[3];
        Material _red, _white, _gold, _can, _wood;
        readonly Material[] _ballMaterials = new Material[3];
        float _spawn;

        public int Hits => _hitsBy[0] + _hitsBy[1];
        public int Throws => _throws[0] + _throws[1];

        protected override void Build()
        {
            _red = Outdoor.Paint(new Color(0.92f, 0.28f, 0.24f), 0.35f, true);
            _white = Outdoor.Paint(new Color(0.97f, 0.97f, 0.95f), 0.35f, true);
            _gold = Outdoor.Paint(new Color(1f, 0.8f, 0.2f), 0.6f, true);
            _can = Outdoor.Paint(new Color(0.3f, 0.6f, 0.9f), 0.7f);
            _wood = Outdoor.Paint(new Color(0.62f, 0.44f, 0.26f), 0.25f);
            for (int p = 0; p < 2; p++)
            {
                _ballMaterials[p] = Outdoor.Paint(p == 0 ? PlayersView.Colors[0] : PlayersView.Colors[1], 0.5f);
                _aims[p] = Crosshair(p);
            }
            Venue();
            _ballMaterials[RivalSide] = Outdoor.Paint(new Color(0.35f, 0.65f, 0.35f), 0.5f);
            _rivalPerson = TakeCharacter("Opponent 1");
            // The rival's stand: a counter with a bucket of balls.
            Outdoor.Solid("Counter", Neon.Cube, _wood, transform, RivalAt + new Vector3(0f, 0.5f, 0.55f), new Vector3(1.1f, 1f, 0.3f));
            Outdoor.Solid("Bucket", Neon.Cylinder, _ballMaterials[RivalSide], transform, RivalAt + new Vector3(-0.35f, 1.1f, 0.55f), new Vector3(0.22f, 0.1f, 0.22f));
            var pill = Look.HudPill(ScreenRoot, "Rival", 24f);
            UiKit.Place(pill.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -150f), new Vector2(360f, 96f));
            _rivalText = Look.Text(pill.transform, "", 30, Color.white, TextAnchor.MiddleCenter);
            UiKit.Fill(_rivalText.rectTransform);
            // A white shelf for the cans with a coloured front.
            Outdoor.Solid("Shelf", Neon.Cube, _white, transform, new Vector3(0f, 0.9f, Plane + 0.3f), new Vector3(7f, 0.06f, 0.5f));
            Outdoor.Solid("Shelf Front", Neon.Cube, Outdoor.Paint(new Color(0.1f, 0.62f, 0.6f), 0.4f), transform, new Vector3(0f, 0.45f, Plane + 0.08f), new Vector3(7f, 0.9f, 0.06f));
            PlaceCamera(new Vector3(0f, 1.7f, -1.2f), new Vector3(0f, 1.6f, Plane));
        }

        /// <summary>A crosshair in the player's colour: a ring with four ticks and a dot, solid paint.</summary>
        Transform Crosshair(int p)
        {
            var paint = Outdoor.Paint(PlayersView.Colors[p], 0.3f);
            var white = Outdoor.Paint(Color.white, 0.3f);
            var aim = new GameObject("Aim " + (p + 1)).transform;
            aim.SetParent(transform, false);
            Outdoor.Solid("Ring", Neon.Ring, paint, aim, Vector3.zero, Vector3.one * 1f, null, false);
            Outdoor.Solid("Edge", Neon.ThinRing, white, aim, new Vector3(0f, 0f, 0.005f), Vector3.one * 1.08f, null, false);
            for (int k = 0; k < 4; k++)
            {
                var d = Quaternion.Euler(0f, 0f, k * 90f) * Vector3.up;
                Outdoor.Solid("Tick", Neon.Cube, paint, aim, d * 0.62f, k % 2 == 0 ? new Vector3(0.06f, 0.3f, 0.02f) : new Vector3(0.3f, 0.06f, 0.02f), null, false);
            }
            Outdoor.Solid("Dot", Neon.Sphere, white, aim, Vector3.zero, Vector3.one * 0.08f, null, false);
            aim.localScale = Vector3.one * 0.35f;
            aim.gameObject.SetActive(false);
            return aim;
        }

        /// <summary>
        /// The target arena by the sea: a back wall of painted target faces between bright columns, our own
        /// banners on top, and stands full of people on both sides; palms and the sea from the beach behind.
        /// </summary>
        void Venue()
        {
            var root = new GameObject("Venue").transform;
            root.SetParent(transform, false);
            Color[] bright = { new Color(1f, 0.5f, 0.2f), new Color(0.98f, 0.78f, 0.18f), new Color(0.1f, 0.62f, 0.6f), new Color(0.95f, 0.35f, 0.42f), new Color(0.2f, 0.5f, 0.92f) };
            float back = Plane + 2.6f;
            var wallPaint = Outdoor.Paint(new Color(0.96f, 0.93f, 0.86f), 0.25f);
            var navy = Outdoor.Paint(new Color(0.1f, 0.16f, 0.3f), 0.35f);
            Outdoor.Solid("Back Wall", Neon.Cube, wallPaint, root, new Vector3(0f, 2.4f, back + 0.2f), new Vector3(17f, 4.8f, 0.3f), null, false);
            // A wall of painted target faces behind the real targets.
            for (int row = 0; row < 3; row++)
                for (int k = 0; k < 7; k++)
                {
                    float x = -6f + k * 2f + (row % 2) * 0.5f, y = 1.1f + row * 1.25f;
                    if (Mathf.Abs(x) > 7.4f) continue;
                    for (int ring = 0; ring < 3; ring++)
                    {
                        var m = ring == 2 ? _gold : ring == 1 ? _white : Outdoor.Paint(bright[(k + row) % bright.Length], 0.3f);
                        float s = 0.9f * (1f - ring * 0.3f);
                        Outdoor.Solid("Face", Neon.Cylinder, m, root, new Vector3(x, y, back - ring * 0.01f), new Vector3(s, 0.01f, s), Quaternion.Euler(90f, 0f, 0f), false);
                    }
                }
            // Columns in bright colours with white tops, and a navy beam with banners.
            for (int k = 0; k <= 8; k++)
            {
                float x = -8f + k * 2f;
                Outdoor.Solid("Column", Neon.Cylinder, Outdoor.Paint(bright[k % bright.Length], 0.35f), root, new Vector3(x, 2.7f, back - 0.25f), new Vector3(0.42f, 2.7f, 0.42f));
                Outdoor.Solid("Capital", Neon.Cube, wallPaint, root, new Vector3(x, 5.5f, back - 0.25f), new Vector3(0.7f, 0.2f, 0.7f), null, false);
            }
            Outdoor.Solid("Beam", Neon.Cube, navy, root, new Vector3(0f, 6.05f, back - 0.2f), new Vector3(17.2f, 0.9f, 0.5f));
            string[] words = { "POKRET ARENA", "SUNČANI OTOK", "GAĐANJE · FINALE" };
            for (int i = 0; i < words.Length; i++)
            {
                var sign = Outdoor.Solid("Banner", Neon.Quad, navy, root, new Vector3(-5.5f + i * 5.5f, 6.05f, back - 0.46f), new Vector3(4.8f, 0.8f, 1f), null, false);
                Arena.Label(sign.transform, words[i], Look.Heavy, 0.055f, i == 0 ? new Color(1f, 0.82f, 0.3f) : Color.white);
            }
            // Bunting from column to column.
            var flag = new Material[bright.Length];
            for (int i = 0; i < bright.Length; i++) flag[i] = Outdoor.Paint(bright[i], 0.2f, true);
            for (int k = 0; k < 8; k++)
                for (int f = 0; f < 6; f++)
                {
                    float u = (f + 0.5f) / 6f, x = -8f + k * 2f + u * 2f, sag = Mathf.Sin(u * Mathf.PI) * 0.35f;
                    Outdoor.Solid("Flag", Outdoor.Cone, flag[(k * 6 + f) % flag.Length], root, new Vector3(x, 5.25f - sag, back - 0.5f), new Vector3(0.22f, 0.3f, 0.02f), Quaternion.Euler(0f, 0f, 180f), false);
                }
            // Stands on both sides, rising away from the range, full of people.
            var step = Outdoor.Paint(new Color(0.86f, 0.86f, 0.84f), 0.2f);
            var seatPaint = Outdoor.Paint(new Color(0.1f, 0.5f, 0.75f), 0.4f);
            var random = new System.Random(3);
            var crowd = new Crowd(41);
            bool simple = GraphicsLevel.Level == 0;
            foreach (float side in new[] { -1f, 1f })
            {
                var facing = Quaternion.Euler(0f, side * -90f + side * -12f, 0f);
                for (int r = 0; r < 6; r++)
                {
                    float x = side * (6.2f + r * 0.95f), y = 0.45f * r;
                    Outdoor.Solid("Step", Neon.Cube, step, root, new Vector3(x, y * 0.5f + 0.2f, 5.5f), new Vector3(0.95f, y + 0.4f, 10f), null, false);
                    Outdoor.Solid("Seats", Neon.Cube, seatPaint, root, new Vector3(x, y + 0.5f, 5.5f), new Vector3(0.5f, 0.12f, 9.6f), null, false);
                    for (int k = 0; k < 18; k++)
                    {
                        if (random.NextDouble() < 0.12) continue;
                        crowd.Add(new Vector3(x, y + 0.56f, 1.2f + k * 0.52f), facing, simple || r > 2);
                    }
                }
                Outdoor.Solid("Stand Back", Neon.Cube, navy, root, new Vector3(side * 12.2f, 2.2f, 5.5f), new Vector3(0.3f, 4.4f, 10f), null, false);
            }
            crowd.Make(root);
            CrowdMotion.Batch(root.gameObject);
        }

        protected override void OnRoundStart()
        {
            foreach (var t in _targets) Destroy(t.t.gameObject);
            _targets.Clear();
            foreach (var b in _balls) Destroy(b.t.gameObject);
            _balls.Clear();
            _throws[0] = _throws[1] = _hitsBy[0] = _hitsBy[1] = _throws[RivalSide] = _hitsBy[RivalSide] = 0;
            _spawn = 0.5f;
            _skill = Rivals.Skill("Gadanje");
            _rivalScore = 0;
            _rivalNext = 2f;
            _rivalTarget = null;
            _rivalNote = "";
            if (Rival) FileLog.Write($"[Targets] Against {Rivals.Name("Gadanje", false)}, skill {_skill:0.00}");
        }

        float Progress => Mathf.Clamp01(PlayTime / RoundLength);

        protected override void OnPlay(float dt)
        {
            _spawn -= dt;
            int wanted = PlayerCount > 1 ? 5 : 4;
            if (_spawn <= 0f && _targets.Count < wanted)
            {
                Spawn();
                _spawn = Mathf.Lerp(1.4f, 0.7f, Progress);
            }
            for (int i = _targets.Count - 1; i >= 0; i--) MoveTarget(_targets[i], i, dt);
            for (int p = 0; p < PlayerCount; p++) Hands(p, dt);
            if (Rival) RivalThrows(dt);
            for (int i = _balls.Count - 1; i >= 0; i--) MoveBall(_balls[i], i, dt);
        }

        // ---------- Targets ----------

        void Spawn()
        {
            float r = Random.value;
            Kind kind = Progress < 0.15f ? Kind.Board : r < 0.4f ? Kind.Board : r < 0.62f ? Kind.Slider : r < 0.82f ? Kind.Cans : Kind.Balloon;
            var target = new Target { kind = kind, phase = Random.Range(0f, 6f) };
            target.t = new GameObject(kind.ToString()).transform;
            target.t.SetParent(transform, false);
            switch (kind)
            {
                case Kind.Board:
                case Kind.Slider:
                    // Rings of red and white with a gold middle, on a post.
                    target.radius = (kind == Kind.Slider ? 0.4f : 0.5f) * Mathf.Lerp(1.1f, 0.8f, Rival ? _skill : 0.5f);
                    for (int ring = 0; ring < 4; ring++)
                    {
                        var m = ring == 3 ? _gold : ring % 2 == 0 ? _red : _white;
                        float s = target.radius * 2f * (1f - ring * 0.24f);
                        Outdoor.Solid("Ring", Neon.Cylinder, m, target.t, new Vector3(0f, 0f, -ring * 0.01f), new Vector3(s, 0.02f, s), Quaternion.Euler(90f, 0f, 0f));
                    }
                    Outdoor.Solid("Post", Neon.Cylinder, _wood, target.t, new Vector3(0f, -1f, 0.05f), new Vector3(0.06f, 1f, 0.06f));
                    target.home = new Vector3(Random.Range(-2.4f, 2.4f), Random.Range(1.2f, 2.4f), Plane);
                    target.speed = kind == Kind.Slider ? Random.Range(0.8f, 1.4f) * Mathf.Lerp(0.9f, 1.4f, Rival ? _skill : 0.5f) * (Random.value < 0.5f ? -1f : 1f) : 0f;
                    target.life = kind == Kind.Slider ? 7f : 9f;
                    break;
                case Kind.Cans:
                    // Three cans in a pyramid on the shelf.
                    target.radius = 0.32f;
                    for (int c = 0; c < 3; c++)
                        Outdoor.Solid("Can", Neon.Cylinder, _can, target.t, new Vector3(c == 2 ? 0f : (c == 0 ? -0.07f : 0.07f), c == 2 ? 0.2f : 0.06f, 0f), new Vector3(0.12f, 0.06f, 0.12f));
                    target.home = new Vector3(Random.Range(-2.8f, 2.8f), 0.93f, Plane + 0.3f);
                    target.life = 9f;
                    break;
                default:
                    // A balloon on a string, floating up.
                    target.radius = 0.28f;
                    Outdoor.Solid("Balloon", Neon.Sphere, Outdoor.Paint(Color.HSVToRGB(Random.value, 0.6f, 0.95f), 0.7f), target.t, Vector3.zero, new Vector3(0.4f, 0.5f, 0.4f));
                    Outdoor.Solid("String", Neon.Cylinder, _white, target.t, new Vector3(0f, -0.5f, 0f), new Vector3(0.008f, 0.25f, 0.008f), null, false);
                    target.home = new Vector3(Random.Range(-2.6f, 2.6f), 0.4f, Plane - 0.5f);
                    target.speed = Random.Range(0.25f, 0.4f) * Mathf.Sqrt(Prefs.Pace);
                    target.life = 10f;
                    break;
            }
            target.t.localPosition = target.home;
            target.t.localScale = Vector3.one * 0.01f;
            _targets.Add(target);
        }

        void MoveTarget(Target target, int index, float dt)
        {
            target.life -= dt;
            float grow = Mathf.Clamp01(target.t.localScale.x + dt * 4f);
            if (target.hit)
            {
                // Hit: falls over backwards and shrinks.
                target.t.localRotation = Quaternion.RotateTowards(target.t.localRotation, Quaternion.Euler(-80f, 0f, 0f), dt * 300f);
                target.t.localScale = Vector3.one * Mathf.Max(0f, target.t.localScale.x - dt * 2f);
                if (target.t.localScale.x <= 0.01f) Remove(index);
                return;
            }
            target.t.localScale = Vector3.one * (target.life < 0.5f ? Mathf.Max(0.01f, target.life * 2f) : grow);
            if (target.kind == Kind.Slider)
            {
                var p = target.t.localPosition;
                p.x += target.speed * dt;
                if (Mathf.Abs(p.x) > 2.7f) target.speed = -Mathf.Sign(p.x) * Mathf.Abs(target.speed);
                target.t.localPosition = p;
            }
            else if (target.kind == Kind.Balloon)
                target.t.localPosition += new Vector3(Mathf.Sin(Time.time + target.phase) * 0.2f * dt, target.speed * dt, 0f);
            if (target.life <= 0f || target.t.localPosition.y > 3.4f) Remove(index);
        }

        void Remove(int index)
        {
            Destroy(_targets[index].t.gameObject);
            _targets.RemoveAt(index);
        }

        // ---------- Throwing ----------

        /// <summary>Where a throw from this hand would land on the targets' plane.</summary>
        static Vector3 AimOf(BodySpace body, int side)
        {
            Vector3 hand = body.Hand(side), shoulder = body.Joint(side == 0 ? BodySpace.LeftShoulder : BodySpace.RightShoulder);
            float x = shoulder.x * 1.3f + (hand.x - shoulder.x) * Gain;
            float y = 1.7f + (hand.y - shoulder.y - 0.25f) * Gain * 0.8f;
            return new Vector3(Mathf.Clamp(x, -3.2f, 3.2f), Mathf.Clamp(y, 0.4f, 3.2f), Plane);
        }

        void Hands(int p, float dt)
        {
            var body = BodyOf(p);
            var aim = _aims[p];
            if (!body.Visible)
            {
                aim.gameObject.SetActive(false);
                return;
            }
            bool showing = false;
            for (int side = 0; side < 2; side++)
            {
                _ready[p, side] -= dt;
                Vector3 hand = body.Hand(side);
                bool up = hand.y > body.Shoulders.y - 0.05f;
                // A throw: the raised hand moves fast (forward or down and across).
                float speed = Mathf.Max(body.HandSpeed(side).magnitude * 0.6f, body.ForwardSpeed(side));
                if (up)
                {
                    showing = true;
                    // The aim is held from while the hand was still: the throw itself moves the hand.
                    if (speed < 0.8f) _aimed[p, side] = AimOf(body, side);
                    aim.position = _aimed[p, side] + Vector3.back * 0.3f;
                }
                if (_raised[p, side] && speed > 1.2f && _ready[p, side] <= 0f)
                {
                    Throw(p, body, side);
                    _ready[p, side] = Cooldown;
                }
                _raised[p, side] = up;
            }
            aim.gameObject.SetActive(showing);
            aim.rotation = Quaternion.identity;
        }

        void Throw(int p, BodySpace body, int side)
        {
            _throws[p]++;
            PoseRecorder.Action("throw");
            var ball = new Ball { player = p, from = body.Hand(side) + new Vector3(0f, 0f, 0.4f), to = _aimed[p, side] != Vector3.zero ? _aimed[p, side] : AimOf(body, side), time = 0f };
            ball.t = Outdoor.Solid("Ball", Neon.Sphere, _ballMaterials[p], transform, ball.from, Vector3.one * 0.14f).transform;
            _balls.Add(ball);
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.5f, 1.3f);
        }

        void MoveBall(Ball ball, int index, float dt)
        {
            ball.time += dt;
            float k = ball.time / BallTime;
            var p = Vector3.LerpUnclamped(ball.from, ball.to, k);
            p.y += Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * 0.6f;
            ball.t.localPosition = p;
            if (k < 1f) return;
            if (k < 1.05f) Land(ball);
            if (k > 1.6f)
            {
                Destroy(ball.t.gameObject);
                _balls.RemoveAt(index);
            }
            else ball.t.localPosition += Vector3.down * (k - 1f) * 4f;
        }

        void Land(Ball ball)
        {
            ball.time = BallTime * 1.05f;
            Target best = null;
            float bestDistance = float.MaxValue;
            foreach (var target in _targets)
            {
                if (target.hit) continue;
                float d = Vector2.Distance(new Vector2(target.t.localPosition.x, target.t.localPosition.y), new Vector2(ball.to.x, ball.to.y));
                if (d < target.radius * target.t.localScale.x + 0.07f && d < bestDistance)
                {
                    best = target;
                    bestDistance = d;
                }
            }
            var color = ball.player == RivalSide ? new Color(0.35f, 0.75f, 0.35f) : PlayerCount > 1 ? PlayersView.Colors[ball.player] : Look.Yellow;
            if (best == null)
            {
                if (ball.player == RivalSide) { Sparks.Burst(ball.to, new Color(0.9f, 0.9f, 0.85f), 6, 1f, 0.04f); return; }
                string near = "none";
                float nearest = float.MaxValue;
                foreach (var target in _targets)
                {
                    float d = Vector2.Distance(new Vector2(target.t.localPosition.x, target.t.localPosition.y), new Vector2(ball.to.x, ball.to.y));
                    if (d < nearest) { nearest = d; near = $"{target.kind} at ({target.t.localPosition.x:0.00}, {target.t.localPosition.y:0.00}), {d:0.00} m away"; }
                }
                FileLog.Write($"[Targets] P{ball.player + 1} miss at ({ball.to.x:0.00}, {ball.to.y:0.00}); nearest {near}");
                Sparks.Burst(ball.to, new Color(0.9f, 0.9f, 0.85f), 6, 1f, 0.04f);
                BreakCombo(ball.player);
                return;
            }
            best.hit = true;
            _hitsBy[ball.player]++;
            if (ball.player == RivalSide)
            {
                // The rival takes it: their points, in their colour.
                int got = best.kind == Kind.Cans ? 60 : best.kind == Kind.Balloon ? 40 : bestDistance / best.radius < 0.28f ? 100 : bestDistance / best.radius < 0.55f ? 50 : 25;
                _rivalScore += got;
                Popup($"{Rivals.Name("Gadanje", false)} +{got}", best.t.localPosition + Vector3.up * 0.6f, color, 52, 0.9f);
                Sparks.Burst(best.t.localPosition, color, 20, 2.2f, 0.05f);
                ArcadeSfx.Play(ArcadeSfx.Thud, 0.5f, 1.1f);
                return;
            }
            AddCombo(ball.player);
            int points;
            string call;
            switch (best.kind)
            {
                case Kind.Cans: points = 60; call = "LIMENKE! +60"; ArcadeSfx.Play(ArcadeSfx.BodyShot, 0.8f, 1.4f); break;
                case Kind.Balloon: points = 40; call = "PUF! +40"; ArcadeSfx.Play(ArcadeSfx.Pop, 0.9f); break;
                default:
                    // Rings: the gold middle, then the inner and outer ones.
                    float share = bestDistance / best.radius;
                    points = share < 0.28f ? 100 : share < 0.55f ? 50 : 25;
                    if (best.kind == Kind.Slider) points += 20;
                    call = share < 0.28f ? $"U SRIDU! +{points}" : $"+{points}";
                    ArcadeSfx.Play(ArcadeSfx.Thud, 0.8f, 1.2f);
                    break;
            }
            int combo = ComboOf(ball.player);
            if (combo >= 3) points += 10 * Mathf.Min(combo - 2, 5);
            AddScore(ball.player, points, best.t.localPosition + Vector3.up * 0.6f, color, call);
            Firework(best.t.localPosition, color, points >= 100);
        }

        /// <summary>A hit bursts like a small firework: a ring of sparks in two colours and a little confetti.</summary>
        static void Firework(Vector3 at, Color color, bool big)
        {
            Sparks.Burst(at, color, big ? 40 : 26, big ? 3.6f : 2.6f, 0.06f);
            Sparks.Burst(at, Color.Lerp(color, Color.white, 0.6f), big ? 24 : 12, big ? 2.2f : 1.6f, 0.05f);
            if (big) { Sparks.Burst(at, Look.Yellow, 30, 4.2f, 0.07f); Confetti.Burst(at, 40, 1.2f, 2.5f); }
        }

        protected override void OnRoundEnd()
        {
            foreach (var aim in _aims) aim.gameObject.SetActive(false);
            if (!Rival) return;
            bool won = PlayerScores[0] > _rivalScore;
            if (won) AddPoints(0, 300);
            _rivalNote = Rivals.Book("Gadanje", won, false);
            FileLog.Write($"[Targets] Over: player {PlayerScores[0]}, rival {_rivalScore} ({_hitsBy[RivalSide]}/{_throws[RivalSide]})");
        }

        // ---------- The rival at the next stand ----------

        void RivalThrows(float dt)
        {
            _rivalNext -= dt;
            if (_rivalTarget != null && (_rivalTarget.hit || !_targets.Contains(_rivalTarget))) _rivalTarget = null;
            if (_rivalNext > 0.4f || _rivalSwing >= 0f) return;
            if (_rivalTarget == null)
            {
                // The best target still free; a good rival goes for the ones worth more.
                float best = float.MinValue;
                foreach (var t in _targets)
                {
                    if (t.hit || t.t.localScale.x < 0.9f || t.life < 1f) continue;
                    float worth = (t.kind == Kind.Cans ? 60f : t.kind == Kind.Balloon ? 40f : 60f) * Mathf.Lerp(0.5f, 1f, _skill) - Mathf.Abs(t.t.localPosition.x - RivalAt.x) * 8f + Random.Range(0f, 30f);
                    if (worth > best) { best = worth; _rivalTarget = t; }
                }
                if (_rivalTarget == null) return;
            }
            if (_rivalNext > 0f) return;
            _rivalSwing = 0f;
        }

        void RivalRelease()
        {
            var target = _rivalTarget;
            _rivalNext = Mathf.Lerp(1.5f, 0.75f, _skill) * Random.Range(0.85f, 1.2f) / Mathf.Sqrt(Prefs.Pace);
            if (target == null || target.hit) return;
            Vector3 goal = target.t.localPosition + (target.kind == Kind.Slider ? new Vector3(target.speed * BallTime, 0f, 0f) : target.kind == Kind.Balloon ? new Vector3(0f, target.speed * BallTime, 0f) : Vector3.zero);
            goal += (Vector3)(Random.insideUnitCircle * Mathf.Lerp(0.42f, 0.14f, _skill));
            goal.z = Plane;
            _throws[RivalSide]++;
            var ball = new Ball { player = RivalSide, from = RivalAt + new Vector3(0.2f, 1.85f, 0.4f), to = goal };
            ball.t = Outdoor.Solid("Ball", Neon.Sphere, _ballMaterials[RivalSide], transform, ball.from, Vector3.one * 0.14f).transform;
            _balls.Add(ball);
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.3f, 1.2f);
            _rivalTarget = null;
        }

        protected override void OnAnyFrame(float dt)
        {
            bool shown = Rival && Current is Phase.Play or Phase.Countdown or Phase.Ready;
            _rivalText.transform.parent.gameObject.SetActive(Rival && Current is Phase.Play or Phase.Countdown);
            if (_rivalPerson != null) _rivalPerson.gameObject.SetActive(Rival);
            if (!Rival || _rivalPerson == null) return;
            bool ahead = PlayerScores[0] >= _rivalScore;
            _rivalText.supportRichText = true;
            _rivalText.text = $"{Rivals.Name("Gadanje", false)}  <b><color=#{(ahead ? "FFFFFF" : "FF8A70")}>{_rivalScore}</color></b>";
            // The rival's arm: aims with the ball up by the ear, then throws through.
            var q = _puppet;
            Vector3 aim = new Vector3(0.22f, 1.75f, -0.05f), through = new Vector3(0.1f, 1.45f, 0.55f), rest = new Vector3(0.2f, 1.05f, 0.15f);
            Vector3 right = rest;
            if (_rivalSwing >= 0f)
            {
                _rivalSwing += dt;
                right = _rivalSwing < 0.35f ? aim : through;
                if (_rivalSwing >= 0.35f && _rivalSwing - dt < 0.35f) RivalRelease();
                if (_rivalSwing > 0.65f) _rivalSwing = -1f;
            }
            else if (_rivalTarget != null && Current == Phase.Play) right = aim;
            float k = 1f - Mathf.Exp(-dt / (_rivalSwing >= 0.35f ? 0.04f : 0.1f));
            q.right = Vector3.Lerp(q.right, right, k);
            q.left = Vector3.Lerp(q.left, _rivalSwing is >= 0f and < 0.35f || (_rivalTarget != null && Current == Phase.Play) ? new Vector3(-0.15f, 1.5f, 0.4f) : new Vector3(-0.2f, 1.05f, 0.1f), k);
            q.dip = 0.03f;
            q.bend = _rivalSwing >= 0.35f ? 0.12f : 0f;
            q.lean = 0f;
            q.stanceWidth = 0.28f;
            q.stanceDepth = 0.18f;
            q.position = RivalAt;
            q.yaw = -12f;
            q.stride = Vector3.zero;
            q.Solve(dt);
            _rivalPerson.pose = q.joints;
            _rivalPerson.source = null;
        }

        protected override string ResultText(bool record, int best) =>
            $"{(PlayerScores[0] > _rivalScore ? "POBJEDA" : "PORAZ")} {PlayerScores[0]} : {_rivalScore}|protiv {Rivals.Name("Gadanje", false)}  ·  pogodaka {_hitsBy[0]} od {_throws[0]} bacanja" + (record ? "  ·  NOVI REKORD!" : $"  ·  Rekord: {best}") + (_rivalNote != "" ? $"\n{_rivalNote}" : "");

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            string Line(int p) => $"{NameOf(p)}: {PlayerScores[p]} ({_hitsBy[p]}/{_throws[p]})";
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{Line(0)}   ·   {Line(1)}";
        }

        // ---------- The simulated players: pick a target, raise the hand where it aims, throw ----------

        readonly Target[] _botChoice = new Target[2];
        readonly Vector2[] _botFix = new Vector2[2];
        readonly float[] _botTime = new float[2];

        Vector3? Hand(int p, BodySpace body, int side)
        {
            if (Current != Phase.Play || side != (p == 0 ? 1 : 0)) return null;
            Target target = _botChoice[p];
            bool Incoming(Target t) => _balls.Exists(b => b.time < BallTime && Vector2.Distance(new Vector2(b.to.x, b.to.y), new Vector2(t.t.localPosition.x, t.t.localPosition.y)) < t.radius + 0.1f);
            if (target != null && (target.hit || !_targets.Contains(target) || target.life < 1.2f || Incoming(target))) target = null;
            float best = float.MaxValue;
            if (target == null) foreach (var t in _targets)
            {
                if (t.hit || t.t.localScale.x < 0.9f || Incoming(t)) continue;
                // Two players aim at their own side.
                if (PlayerCount > 1 && (p == 0 ? t.t.localPosition.x > -0.2f : t.t.localPosition.x < 0.2f)) continue;
                float d = Mathf.Abs(t.t.localPosition.x - body.Shoulders.x * 1.3f);
                if (d < best) { best = d; target = t; }
            }
            if (target == null) return null;
            if (target != _botChoice[p])
            {
                _botChoice[p] = target;
                _botTime[p] = 0f;
                _botFix[p] *= 0.5f;
            }
            // Hand place for that aim: the inverse of AimOf.
            Vector3 shoulder = body.Joint(side == 0 ? BodySpace.LeftShoulder : BodySpace.RightShoulder);
            Vector3 goal = target.t.localPosition + (target.kind == Kind.Slider ? new Vector3(target.speed * BallTime, 0f, 0f) : target.kind == Kind.Balloon ? new Vector3(0f, target.speed * BallTime, 0f) : Vector3.zero);
            float x = shoulder.x + (goal.x - shoulder.x * 1.3f) / Gain;
            float y = shoulder.y + 0.25f + (goal.y - 1.7f) / (Gain * 0.8f);
            _botTime[p] += Time.deltaTime;
            // Like a person, the bot watches the aim ring and corrects the hand while aiming.
            if (body.Hand(side).y > body.Shoulders.y - 0.05f && _botTime[p] % 1.3f < 0.9f)
            {
                Vector3 error = goal - AimOf(body, side);
                _botFix[p] += new Vector2(error.x / Gain, error.y / (Gain * 0.8f)) * Time.deltaTime * 3f;
                _botFix[p] = Vector2.ClampMagnitude(_botFix[p], 0.25f);
            }
            x += _botFix[p].x;
            y += _botFix[p].y;
            // Aim for most of a second (the hand must settle), throw (straight forward), then aim again.
            float cycle = Mathf.Repeat(_botTime[p], 1.3f);
            return new Vector3(x, y, cycle > 0.95f && cycle < 1.15f ? -0.5f : 0.3f);
        }

        public Vector3? BotHand(int side) => Hand(0, Body, side);
        public float? BotStep() => null;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                int player = p;
                BotDriver.Drive(simulators[p], side => Hand(player, body, side), null, 0f, null, p == 0 ? -0.8f : 0.8f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: throws {_throws[0]}/{_throws[1]}, hits {_hitsBy[0]}/{_hitsBy[1]}" + (Rival ? $", rival {_skill:0.00} {_hitsBy[RivalSide]}/{_throws[RivalSide]} for {_rivalScore}" : "");
            bool ok = true;
            // Alone the rival takes some targets first, so fewer of the player's balls find one.
            for (int p = 0; p < PlayerCount; p++) ok &= _throws[p] >= 6 && _hitsBy[p] >= _throws[p] * (Rival ? 0.2f : 0.3f);
            if (Rival) ok &= _throws[RivalSide] >= 5;
            return ok;
        }
    }
}
