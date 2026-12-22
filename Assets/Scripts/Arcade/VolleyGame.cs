using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Odbojka na pijesku: one player, or a team of two, against a team of two. The other team plays three kinds of
    /// ball: a high LOB (hit it back over the net with raised hands, or SMASH it with a fast downward swing), a fast
    /// low ATTACK (RECEIVE it with the hands together in front of the body: the ball goes up again, to the partner
    /// in a team, and then gets hit over), and an attack at the net that can be BLOCKED with both hands high above
    /// the head while their hitter jumps. A ball the other team cannot reach is a point; a ball missed is theirs.
    /// </summary>
    public sealed class VolleyGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float HitZ = 0.3f, NetZ = 4.2f, FarZ = 8.5f, HalfWidth = 2.8f, Reach = 0.5f, BallRadius = 0.13f;

        enum Flight { Wait, Block, ToPlayer, ToThem, Down }
        enum Ball { Lob, Attack, Set }

        protected override string Title => "ODBOJKA";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override bool HandsUpWanted => _flight == Flight.Block || _flight == Flight.ToPlayer && _ballKind != Ball.Attack;
        protected override string HowTo =>
            "VISOKA lopta: udari je podignutim rukama (brzo prema dolje = SMEČ!).\nNISKI napad: ruke spojene ispred tijela = PRIJEM.\nKad njihov igrač skoči na mreži: obje ruke visoko = BLOK!";
        protected override Color Accent => Look.TealBright;
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;
        protected override Color[] HandColors => new[] { new Color(1f, 0.8f, 0.55f), new Color(1f, 0.8f, 0.55f) };

        Transform _ball, _shadow, _marker;
        Material _markerMaterial;
        readonly Runner[] _them = new Runner[2];
        readonly float[] _theirX = { -1.3f, 1.3f };
        Flight _flight;
        Ball _ballKind;
        Vector3 _from, _to;
        float _time, _duration, _height, _wait, _theirMiss;
        int _rally, _catcher, _receiver, _hitter, _touches;
        Text _tally;

        public int Hits { get; private set; }
        public int Served { get; private set; }
        public int Ours { get; private set; }
        public int Theirs { get; private set; }
        public int Smashes { get; private set; }
        public int Receives { get; private set; }
        public int Blocks { get; private set; }
        public int Passes { get; private set; }
        readonly int[] _hitsBy = new int[2];

        protected override void Build()
        {
            Court();
            _ball = Outdoor.Solid("Ball", Neon.Sphere, Outdoor.Painted(Panels(), Color.white, 0.35f), transform, Vector3.zero, Vector3.one * BallRadius * 2f, null, true).transform;
            _shadow = Neon.Shape("Ball Shadow", Neon.Quad, Neon.Fade(new Color(0.15f, 0.12f, 0.05f, 0.35f), Neon.Dot), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _markerMaterial = Neon.Additive(Color.white, 1f, Texture2D.whiteTexture);
            _marker = Neon.Shape("Marker", Neon.ThinRing, _markerMaterial, transform).transform;
            _marker.localScale = Vector3.one * 0.4f;

            var skin = Outdoor.Glass(new Color(1f, 0.6f, 0.5f), 0.5f, 0.5f);
            var shirt = Outdoor.Glass(new Color(1f, 0.35f, 0.3f), 0.6f, 0.5f);
            for (int i = 0; i < 2; i++)
            {
                _them[i] = Runner.Wrap(i == 0 ? "Left Opponent" : "Right Opponent", transform, Opponent(i + 1), skin, shirt);
                _them[i].transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }

            var back = Look.HudPill(ScreenRoot, "Tally", 26f);
            UiKit.Place(back.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(420f, 64f));
            _tally = Look.Text(back.transform, "", 38, Color.white);
            UiKit.Fill(_tally.rectTransform);
            PlaceCamera(new Vector3(0f, 1.7f, -1.3f), new Vector3(0f, 1.8f, 6f));
        }

        void Court()
        {
            // Blue tape lines on the sand, a net on two posts with a white band on top.
            var tape = Outdoor.Paint(new Color(0.2f, 0.5f, 0.95f), 0.3f);
            void Line(Vector3 at, Vector3 size) => Outdoor.Solid("Line", Neon.Cube, tape, transform, at, size, null, false);
            float back = -1.6f, far = NetZ + (NetZ - back);
            Line(new Vector3(-HalfWidth, 0.01f, (back + far) * 0.5f), new Vector3(0.06f, 0.01f, far - back));
            Line(new Vector3(HalfWidth, 0.01f, (back + far) * 0.5f), new Vector3(0.06f, 0.01f, far - back));
            Line(new Vector3(0f, 0.01f, back), new Vector3(HalfWidth * 2f, 0.01f, 0.06f));
            Line(new Vector3(0f, 0.01f, far), new Vector3(HalfWidth * 2f, 0.01f, 0.06f));
            var pole = Outdoor.Paint(new Color(0.95f, 0.95f, 0.95f), 0.5f);
            foreach (float x in new[] { -HalfWidth - 0.4f, HalfWidth + 0.4f })
                Outdoor.Solid("Net Post", Neon.Cylinder, pole, transform, new Vector3(x, 1.25f, NetZ), new Vector3(0.09f, 1.25f, 0.09f));
            var net = Neon.Shape("Net", Neon.Quad, Neon.Fade(new Color(0.12f, 0.12f, 0.15f, 0.55f), Neon.Grid(40, 8)), transform).transform;
            net.position = new Vector3(0f, 1.95f, NetZ);
            net.localScale = new Vector3(HalfWidth * 2f + 0.8f, 0.9f, 1f);
            Outdoor.Solid("Net Band", Neon.Cube, Outdoor.Paint(Color.white, 0.3f), transform, new Vector3(0f, 2.42f, NetZ), new Vector3(HalfWidth * 2f + 0.8f, 0.07f, 0.03f), null, false);
        }

        protected override void OnRoundStart()
        {
            Hits = Served = Ours = Theirs = Smashes = Receives = Blocks = Passes = 0;
            _hitsBy[0] = _hitsBy[1] = 0;
            _rally = 0;
            Serve(1.2f);
            Tally();
        }

        float Progress => Mathf.Clamp01(PlayTime / RoundLength);

        void Serve(float delay)
        {
            _flight = Flight.Wait;
            _wait = delay;
            _ball.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
            _shadow.gameObject.SetActive(false);
        }

        /// <summary>Which player the other team plays to: in a team, mostly the one further from the last ball.</summary>
        int PickReceiver() => PlayerCount < 2 ? 0 : Random.value < 0.5f ? 0 : 1;

        /// <summary>The other team plays the ball over: a lob, an attack, or (from the net) an attack that can be blocked.</summary>
        void TheyPlay(Vector3 from)
        {
            _receiver = PickReceiver();
            float attack = Mathf.Lerp(0.2f, 0.45f, Progress);
            float r = Random.value;
            if (_rally > 0 && r < attack * 0.5f) StartBlock(from);
            else if (r < attack) ToPlayer(from, Ball.Attack, _receiver);
            else ToPlayer(from, Ball.Lob, _receiver);
        }

        /// <summary>Their hitter jumps at the net: a short window to block with both hands high.</summary>
        void StartBlock(Vector3 from)
        {
            _flight = Flight.Block;
            _time = 0f;
            _duration = 0.9f / Mathf.Sqrt(Prefs.Pace);
            var body = BodyOf(_receiver);
            float x = Mathf.Clamp(body.Visible ? body.Shoulders.x + Random.Range(-0.4f, 0.4f) : 0f, -2f, 2f);
            _hitter = Mathf.Abs(_theirX[0] - x) < Mathf.Abs(_theirX[1] - x) ? 0 : 1;
            _from = new Vector3(x, 2.9f, NetZ + 0.4f);
            _ball.gameObject.SetActive(true);
            _shadow.gameObject.SetActive(true);
            _ball.position = from;
            _marker.gameObject.SetActive(false);
            ShowBanner(PlayerCount > 1 ? $"BLOK! {NameOf(_receiver)}" : "BLOK!", Look.Orange, 0.8f);
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.6f, 0.8f);
        }

        /// <summary>The ball goes to a spot reachable by the player: above them for a lob or a set, chest height for an attack.</summary>
        void ToPlayer(Vector3 from, Ball kind, int player)
        {
            var body = BodyOf(player);
            float centre = body.Visible ? Mathf.Clamp(body.Shoulders.x, -2f, 2f) : 0f;
            float head = body.Visible ? body.Shoulders.y : 1.45f;
            _receiver = player;
            _ballKind = kind;
            _from = from;
            switch (kind)
            {
                case Ball.Attack:
                    _to = new Vector3(Mathf.Clamp(centre + Random.Range(-0.4f, 0.4f), -2.3f, 2.3f), head - 0.4f, HitZ);
                    _duration = Random.Range(0.95f, 1.15f) / Prefs.Pace;
                    _height = 0.5f;
                    break;
                case Ball.Set:
                    _to = new Vector3(Mathf.Clamp(centre + Random.Range(-0.2f, 0.2f), -2.3f, 2.3f), head + 0.55f, HitZ);
                    _duration = 1.2f;
                    _height = 1.6f;
                    break;
                default:
                    _to = new Vector3(Mathf.Clamp(centre + Random.Range(-0.7f, 0.7f), -2.3f, 2.3f), head + Random.Range(0.4f, 0.65f), HitZ);
                    _duration = Random.Range(1.45f, 1.75f) / Prefs.Pace;
                    _height = 2.2f;
                    break;
            }
            _time = 0f;
            _flight = Flight.ToPlayer;
            _ball.gameObject.SetActive(true);
            _marker.gameObject.SetActive(true);
            _shadow.gameObject.SetActive(true);
            _marker.position = _to;
            _marker.localScale = Vector3.one * (kind == Ball.Attack ? 0.55f : 0.4f);
        }

        protected override void OnAnyFrame(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                // The other team moves towards where the ball will come down; the hitter to the net.
                float target = (i == 0 ? -1.3f : 1.3f);
                float z = FarZ - 1.5f;
                if (_flight == Flight.ToThem && i == _catcher) target = _to.x;
                if (_flight == Flight.Block && i == _hitter) { target = _from.x; z = NetZ + 0.6f; }
                float before = _theirX[i];
                _theirX[i] = Mathf.MoveTowards(_theirX[i], target, dt * 2.6f);
                float jump = _flight == Flight.Block && i == _hitter ? Mathf.Sin(Mathf.Clamp01(_time / _duration) * Mathf.PI) * 0.7f : 0f;
                var at = _them[i].transform.position;
                float shownZ = Mathf.MoveTowards(at.z, z, dt * 5f);
                _them[i].transform.position = new Vector3(_theirX[i], jump, shownZ);
                float moving = Mathf.Abs(_theirX[i] - before) / Mathf.Max(dt, 0.001f);
                if (_flight == Flight.ToThem && i == _catcher && _time > _duration - 0.35f) _them[i].Pose(0f, 0f, 160f);
                else if (_flight == Flight.Block && i == _hitter) _them[i].Pose(20f, 30f, 170f);
                else _them[i].Run(moving * 1.5f, dt);
            }
        }

        protected override void OnPlay(float dt)
        {
            switch (_flight)
            {
                case Flight.Wait:
                    _wait -= dt;
                    if (_wait <= 0f)
                    {
                        Served++;
                        _touches = 0;
                        TheyPlay(new Vector3(Random.Range(-1.5f, 1.5f), 2.4f, FarZ - 1f));
                        ArcadeSfx.Play(ArcadeSfx.Hit, 0.6f, 0.8f);
                    }
                    return;
                case Flight.Block:
                    _time += dt;
                    // The ball goes up to their hitter, who hits it at the top of the jump.
                    float k = Mathf.Clamp01(_time / _duration);
                    _ball.position = Vector3.Lerp(_ball.position, _from + Vector3.up * 0.15f, 1f - Mathf.Exp(-dt / 0.12f));
                    Shadow(_ball.position);
                    if (k > 0.35f && TryBlock()) return;
                    if (k >= 1f)
                    {
                        ArcadeSfx.Play(ArcadeSfx.Hit, 0.9f, 0.7f);
                        ToPlayer(_ball.position, Ball.Attack, _receiver);
                    }
                    return;
                case Flight.ToPlayer:
                    Move(dt);
                    float left = _duration - _time;
                    Neon.Tint(_markerMaterial, _ballKind == Ball.Attack ? Look.Orange : Color.white, 0.4f + Mathf.Clamp01(1f - left) * 2f);
                    if (left < 0.32f && left > -0.25f && TryHit()) return;
                    if (left <= -0.25f) Drop(false);
                    return;
                case Flight.ToThem:
                    Move(dt);
                    if (_time >= _duration)
                    {
                        // Does the other team get to it?
                        float gap = Mathf.Abs(_theirX[_catcher] - _to.x);
                        bool reached = gap < 0.65f && Random.value > _theirMiss;
                        if (reached)
                        {
                            _rally++;
                            _touches = 0;
                            ArcadeSfx.Play(ArcadeSfx.Hit, 0.6f, 0.85f);
                            TheyPlay(_ball.position);
                        }
                        else Drop(true);
                    }
                    return;
                case Flight.Down:
                    _time += dt;
                    _ball.position += Vector3.down * dt * 3f;
                    if (_ball.position.y < BallRadius) _ball.position = new Vector3(_ball.position.x, BallRadius, _ball.position.z);
                    if (_time > 0.8f) Serve(0.6f);
                    return;
            }
        }

        void Move(float dt)
        {
            _time += dt;
            float k = _time / _duration;
            var p = Vector3.LerpUnclamped(_from, _to, k);
            p.y += 4f * _height * k * (1f - k);
            _ball.position = p;
            _ball.Rotate(dt * 300f, dt * 120f, 0f, Space.Self);
            Shadow(p);
        }

        void Shadow(Vector3 p)
        {
            _shadow.position = new Vector3(p.x, 0.02f, p.z);
            _shadow.localScale = Vector3.one * Mathf.Lerp(0.5f, 0.2f, Mathf.Clamp01(p.y / 4f));
        }

        bool TryBlock()
        {
            for (int p = 0; p < PlayerCount; p++)
            {
                var body = BodyOf(p);
                if (!body.Visible) continue;
                Vector3 a = body.Hand(0), b = body.Hand(1);
                float top = body.Head.y + 0.1f;
                if (a.y < top || b.y < top) continue;
                if (Mathf.Abs((a.x + b.x) * 0.5f - _from.x) > 0.7f) continue;
                Blocks++;
                _hitsBy[p]++;
                Pose.PoseRecorder.Action("block");
                AddCombo(p);
                AddScore(p, 40, new Vector3(_from.x, 2.4f, 2f), PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, "BLOK! +40");
                ArcadeSfx.Play(ArcadeSfx.Thud, 1f, 1.1f);
                Sparks.Burst(_ball.position, Color.white, 24, 2.8f, 0.06f);
                Shake(0.05f);
                // Blocked: the ball drops straight down on their side.
                _from = _ball.position;
                _to = new Vector3(_from.x, 0.1f, NetZ + 1.2f);
                _duration = 0.6f;
                _height = 0.1f;
                _time = 0f;
                _catcher = _hitter;
                _theirMiss = 1f;
                _flight = Flight.ToThem;
                return true;
            }
            return false;
        }

        bool TryHit()
        {
            int first = _receiver, count = PlayerCount;
            for (int n = 0; n < count; n++)
            {
                int p = (first + n) % count;
                var body = BodyOf(p);
                if (!body.Visible) continue;
                if (_ballKind == Ball.Attack ? Receive(p, body) : Overhead(p, body)) return true;
            }
            return false;
        }

        /// <summary>A low attack: met with the hands in front of the body, together for a clean receive.</summary>
        bool Receive(int p, BodySpace body)
        {
            Vector3 a = body.Hand(0), b = body.Hand(1);
            Vector3 middle = (a + b) * 0.5f;
            bool together = Vector2.Distance(new Vector2(a.x, a.y), new Vector2(b.x, b.y)) < 0.35f;
            Vector2 ball = new Vector2(_ball.position.x, _ball.position.y);
            float near = together ? Vector2.Distance(new Vector2(middle.x, middle.y), ball)
                : Mathf.Min(Vector2.Distance(new Vector2(a.x, a.y), ball), Vector2.Distance(new Vector2(b.x, b.y), ball));
            if (near > (together ? Reach + 0.1f : Reach - 0.1f)) return false;
            // One hand alone must move to the ball: resting hands do not save it.
            if (!together && Mathf.Max(body.HandSpeed(0).magnitude, body.HandSpeed(1).magnitude) < 0.8f) return false;
            Receives++;
            _hitsBy[p]++;
            _touches++;
            Pose.PoseRecorder.Action("receive");
            AddCombo(p);
            int points = together ? 25 : 10;
            AddScore(p, points, _ball.position + Vector3.up * 0.3f, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, together ? $"PRIJEM! +{points}" : $"SPAŠENO +{points}");
            ArcadeSfx.Play(ArcadeSfx.Thud, 0.8f, 1.3f);
            Sparks.Burst(_ball.position, Color.white, 12, 2f, 0.05f);
            // The ball goes up again: to the partner in a team (a pass), or back above the same player.
            int next = PlayerCount > 1 ? 1 - p : p;
            if (next != p) Passes++;
            if (next != p) Popup("DODAJ!", new Vector3(BodyOf(next).Shoulders.x, 2.4f, 1.5f), Look.Yellow, 50, 0.9f);
            ToPlayer(_ball.position, Ball.Set, next);
            return true;
        }

        /// <summary>A lob or a set: hit over the net with a raised hand; a fast downward swing is a smash.</summary>
        bool Overhead(int p, BodySpace body)
        {
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = body.Hand(side);
                if (hand.y < body.Shoulders.y + 0.05f) continue;
                float distance = Vector2.Distance(new Vector2(hand.x, hand.y), new Vector2(_ball.position.x, _ball.position.y));
                if (distance > Reach) continue;
                Vector3 swing = body.HandSpeed(side);
                bool smash = swing.y < -1.6f || body.ForwardSpeed(side) > 1.3f || _ballKind == Ball.Set && swing.magnitude > 2f;
                Hits++;
                _hitsBy[p]++;
                if (smash) Smashes++;
                Pose.PoseRecorder.Action(smash ? "smash" : "hit");
                AddCombo(p);
                int points = (smash ? 30 : 10) + 2 * Mathf.Min(ComboOf(p), 10);
                string call = smash ? $"SMEČ! +{points}" : _rally > 1 ? $"IZMJENA {_rally}! +{points}" : null;
                AddScore(p, points, _ball.position + Vector3.up * 0.3f, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, call);
                ArcadeSfx.Play(smash ? ArcadeSfx.Cross : ArcadeSfx.Hit, 0.9f, Random.Range(1f, 1.15f));
                Sparks.Burst(_ball.position, Color.white, smash ? 28 : 16, smash ? 3.4f : 2.4f, 0.05f);
                if (smash) Shake(0.04f);
                // Where it goes: the side of the ball the hand hit, and the hand's sideways swing.
                float aim = (_ball.position.x - hand.x) * 2.5f + swing.x * 0.5f + Random.Range(-0.8f, 0.8f);
                float target = Mathf.Clamp(_ball.position.x * 0.5f + aim, -HalfWidth + 0.3f, HalfWidth - 0.3f);
                _from = _ball.position;
                _to = new Vector3(target, smash ? 0.4f : 0.9f, FarZ - (smash ? 2f : 1.2f));
                _duration = smash ? 0.75f : 1.25f;
                _height = smash ? 0.3f : 1.6f;
                _time = 0f;
                _flight = Flight.ToThem;
                _catcher = Mathf.Abs(_theirX[0] - target) < Mathf.Abs(_theirX[1] - target) ? 0 : 1;
                // How likely they miss it: more after a smash, and more as the rally goes on (they tire too).
                _theirMiss = (smash ? 0.45f : Mathf.Min(0.12f + _rally * 0.05f, 0.4f)) / Prefs.Pace;
                _marker.gameObject.SetActive(false);
                return true;
            }
            return false;
        }

        void Drop(bool ours)
        {
            _flight = Flight.Down;
            _time = 0f;
            _marker.gameObject.SetActive(false);
            Sparks.Dust(new Vector3(_ball.position.x, 0.08f, _ball.position.z), new Color(0.76f, 0.63f, 0.43f));
            if (ours)
            {
                Ours++;
                for (int p = 0; p < PlayerCount; p++)
                    AddScore(p, 50, new Vector3(PlayerCount > 1 ? (p == 0 ? -0.8f : 0.8f) : _ball.position.x, 2f, _ball.position.z), Look.Green, "POEN! +50");
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.7f);
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.35f);
            }
            else
            {
                Theirs++;
                for (int p = 0; p < PlayerCount; p++) BreakCombo(p);
                Popup("POEN ZA NJIH", new Vector3(0f, 2f, 1f), Look.Coral, 56, 1.1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.5f);
            }
            _rally = 0;
            Tally();
        }

        void Tally() => _tally.text = $"{(PlayerCount > 1 ? "MI" : "TI")} {Ours}  -  {Theirs} ONI";

        protected override string ResultText(bool record, int best) =>
            $"{FinalScore}|Poeni {Ours} : {Theirs}  ·  smečeva {Smashes}, blokova {Blocks}" + (record ? "  ·  NOVI REKORD!" : $"  ·  Rekord: {best}");

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            string team = Ours > Theirs ? "TIM POBJEĐUJE!" : Ours == Theirs ? "NERIJEŠENO!" : "ONI POBJEĐUJU";
            return $"{team} {Ours} : {Theirs}|{NameOf(0)}: {PlayerScores[0]}   ·   {NameOf(1)}: {PlayerScores[1]}" +
                   (winner >= 0 ? $"   ·   najbolji: {NameOf(winner)}" : "");
        }

        static Texture2D _panels;

        /// <summary>A volleyball: white, yellow and blue curved panels.</summary>
        static Texture2D Panels()
        {
            if (_panels != null) return _panels;
            const int size = 128;
            _panels = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var colors = new[] { new Color(1f, 1f, 1f), new Color(1f, 0.82f, 0.2f), new Color(0.2f, 0.45f, 0.9f) };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float band = u * 3f + Mathf.Sin(v * Mathf.PI * 2f) * 0.35f;
                    int i = Mathf.FloorToInt(Mathf.Repeat(band, 3f));
                    float edge = Mathf.Abs(Mathf.Repeat(band, 1f) - 0.5f);
                    pixels[y * size + x] = edge > 0.46f ? new Color(0.35f, 0.35f, 0.4f) : colors[i];
                }
            _panels.SetPixels32(pixels);
            _panels.Apply(true);
            _panels.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _panels;
        }

        // ---------- The simulated players ----------

        Vector3? Hand(int p, BodySpace body, int side)
        {
            if (_flight == Flight.Block && p == _receiver)
                return new Vector3(_from.x + (side == 0 ? -0.15f : 0.15f), body.Head.y + 0.45f, 0.3f);
            if (_flight != Flight.ToPlayer || p != _receiver) return null;
            float left = _duration - _time;
            if (left > 0.7f) return null;
            // Hands together in front for an attack; both hands up under a lob, the right one a little to the side.
            if (_ballKind == Ball.Attack) return _to + new Vector3(side == 0 ? -0.05f : 0.05f, 0f, 0f);
            return _to + new Vector3(side == 0 ? -0.12f : 0.12f, -0.1f, 0f);
        }

        float? Step(int p)
        {
            if (p != _receiver) return null;
            if (_flight == Flight.Block) return _from.x;
            return _flight == Flight.ToPlayer ? _to.x : (float?)null;
        }

        public Vector3? BotHand(int side) => Hand(0, Body, side);
        public float? BotStep() => Step(0);
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                int player = p;
                BotDriver.Drive(simulators[p], side => Hand(player, body, side), PlayerCount > 1 ? Step(player) : Step(0), 0f, null, p == 0 ? -0.9f : 0.9f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: hits {Hits}, receives {Receives}, passes {Passes}, blocks {Blocks}, smashes {Smashes}, by player {_hitsBy[0]}/{_hitsBy[1]}, serves {Served}, points {Ours} : {Theirs}";
            int touches = Hits + Receives + Blocks;
            bool ok = Hits >= 5 && Ours + Theirs > 0 && touches >= Theirs * 2;
            if (PlayerCount > 1) ok &= _hitsBy[0] >= 2 && _hitsBy[1] >= 2;
            return ok;
        }
    }
}
