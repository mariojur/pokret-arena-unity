using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Stolni tenis: a table, a net and a quick opponent. The ball bounces once on the player's half and comes up to
    /// them; a swing of the bat through it sends it back. An upward swing is TOPSPIN (faster, dips onto the table),
    /// a downward swing on a high ball is a SMASH. For two it is doubles: the players must take turns, as in real
    /// doubles; the ring and the name show whose turn it is.
    /// </summary>
    public sealed class TableTennisGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float TableNear = 0.45f, TableLength = 2.74f, TableTop = 0.76f, HalfWidth = 0.76f, HitZ = 0.2f, BallRadius = 0.025f;

        enum State { Wait, ToPlayer, ToThem }

        protected override string Title => "STOLNI TENIS";
        protected override bool TwoPlayers => true;
        protected override string HowTo =>
            "Loptica odskoči na tvojoj polovici i dođe do tebe: zamahni reketom kroz nju!\nZamah prema gore = TOPSPIN, prema dolje na visoku lopticu = SMEČ.\nU dvoje: igrate na izmjenu, kao pravi parovi.";
        protected override Color Accent => Look.Sky;
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;
        protected override PlayerAvatar.Gear HandGear => PlayerAvatar.Gear.Paddle;
        protected override Color[] HandColors => new[] { Look.Orange, Look.Orange };
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Park);

        Transform _ball, _shadow, _marker, _rival, _rivalBat;
        Material _markerMaterial;
        State _state;
        Vector3 _from, _bounce, _to;
        float _time, _first, _second, _wait, _rivalX, _miss;
        int _rally, _turn, _lastHitter, _ours, _theirs;
        bool _bounced;
        Text _tally;

        public int Returns { get; private set; }
        public int Topspins { get; private set; }
        public int Smashes { get; private set; }
        readonly int[] _returnsBy = new int[2];

        float FarZ => TableNear + TableLength;
        float NetZ => TableNear + TableLength * 0.5f;

        protected override void Build()
        {
            // A blue table with white lines on four legs, a net across the middle.
            var top = Outdoor.Paint(new Color(0.12f, 0.35f, 0.62f), 0.35f);
            var white = Outdoor.Paint(Color.white, 0.4f);
            var dark = Outdoor.Paint(new Color(0.2f, 0.2f, 0.22f), 0.4f);
            Outdoor.Solid("Table", Neon.Cube, top, transform, new Vector3(0f, TableTop - 0.02f, NetZ), new Vector3(HalfWidth * 2f, 0.04f, TableLength));
            Outdoor.Solid("Line Middle", Neon.Cube, white, transform, new Vector3(0f, TableTop + 0.001f, NetZ), new Vector3(0.02f, 0.002f, TableLength), null, false);
            foreach (float x in new[] { -HalfWidth + 0.01f, HalfWidth - 0.01f })
                Outdoor.Solid("Line Side", Neon.Cube, white, transform, new Vector3(x, TableTop + 0.001f, NetZ), new Vector3(0.02f, 0.002f, TableLength), null, false);
            foreach (float z in new[] { TableNear + 0.01f, FarZ - 0.01f })
                Outdoor.Solid("Line End", Neon.Cube, white, transform, new Vector3(0f, TableTop + 0.001f, z), new Vector3(HalfWidth * 2f, 0.002f, 0.02f), null, false);
            foreach (float x in new[] { -HalfWidth + 0.1f, HalfWidth - 0.1f })
                foreach (float z in new[] { TableNear + 0.2f, FarZ - 0.2f })
                    Outdoor.Solid("Leg", Neon.Cube, dark, transform, new Vector3(x, (TableTop - 0.04f) * 0.5f, z), new Vector3(0.05f, TableTop - 0.04f, 0.05f));
            BuildBox();
            var net = Neon.Shape("Net", Neon.Quad, Neon.Fade(new Color(0.1f, 0.1f, 0.12f, 0.6f), Neon.Grid(40, 4)), transform).transform;
            net.position = new Vector3(0f, TableTop + 0.0763f, NetZ);
            net.localScale = new Vector3(HalfWidth * 2f + 0.3f, 0.1525f, 1f);
            Outdoor.Solid("Net Band", Neon.Cube, white, transform, new Vector3(0f, TableTop + 0.15f, NetZ), new Vector3(HalfWidth * 2f + 0.3f, 0.012f, 0.012f), null, false);

            _ball = Outdoor.Solid("Ball", Neon.Sphere, Outdoor.Paint(new Color(1f, 0.6f, 0.2f), 0.5f), transform, Vector3.zero, Vector3.one * BallRadius * 2f, null, false).transform;
            var trail = _ball.gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.12f;
            trail.widthMultiplier = BallRadius * 1.6f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            trail.sharedMaterial = Neon.Particles(new Color(1f, 0.85f, 0.6f, 0.5f));
            _shadow = Neon.Shape("Ball Shadow", Neon.Quad, Neon.Fade(new Color(0.05f, 0.05f, 0.1f, 0.4f), Neon.Dot), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _shadow.localScale = Vector3.one * 0.08f;
            _markerMaterial = Neon.Additive(Color.white, 1f, Texture2D.whiteTexture);
            _marker = Neon.Shape("Marker", Neon.ThinRing, _markerMaterial, transform).transform;
            _marker.localScale = Vector3.one * 0.22f;

            // The opponent: a real player across the table with a bat.
            _rival = new GameObject("Rival").transform;
            _rival.SetParent(transform, false);
            var person = Opponent(1);
            if (person != null)
            {
                person.transform.SetParent(_rival, false);
                person.transform.localPosition = Vector3.zero;
                person.transform.localRotation = Quaternion.identity;
                PoseCharacter.FaceForward(person);
                person.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * person.transform.localRotation;
            }
            _rivalBat = new GameObject("Rival Bat").transform;
            _rivalBat.SetParent(_rival, false);
            Outdoor.Solid("Blade", Neon.Cylinder, Outdoor.Paint(new Color(0.85f, 0.15f, 0.12f), 0.45f), _rivalBat, Vector3.zero, new Vector3(0.15f, 0.01f, 0.16f), Quaternion.Euler(90f, 0f, 0f));
            _rival.position = new Vector3(0f, 0f, FarZ + 0.7f);

            var back = Look.HudPill(ScreenRoot, "Tally", 26f);
            UiKit.Place(back.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(560f, 60f));
            _tally = Look.Text(back.transform, "", 32, Color.white);
            UiKit.Fill(_tally.rectTransform);
            PlaceCamera(new Vector3(0f, 1.55f, -1.1f), new Vector3(0f, 0.85f, 2.6f));
        }

        // A match box like at a real tournament: a rubber floor, low barrier boards with
        // our own made-up names round it, and an umpire's desk beside the net.
        void BuildBox()
        {
            const float halfX = 3.2f, halfZ = 5.6f;
            var floor = Outdoor.Paint(new Color(0.62f, 0.2f, 0.16f), 0.25f);
            Outdoor.Solid("Box Floor", Neon.Cube, floor, transform, new Vector3(0f, -0.01f, NetZ), new Vector3(halfX * 2f, 0.02f, halfZ * 2f), null, false);
            var edge = Outdoor.Paint(new Color(0.95f, 0.95f, 0.92f), 0.3f);
            foreach (float x in new[] { -halfX + 0.25f, halfX - 0.25f })
                Outdoor.Solid("Box Line", Neon.Cube, edge, transform, new Vector3(x, 0.002f, NetZ), new Vector3(0.05f, 0.004f, halfZ * 2f - 0.5f), null, false);

            string[] names = { "POKRET ARENA", "BRZA LOPTICA", "POKRET ARENA", "ZELENI PARK" };
            Color[] colors = { new Color(0.08f, 0.2f, 0.45f), new Color(0.06f, 0.42f, 0.5f) };
            int n = 0;
            void Board(Vector3 at, float yaw, float width)
            {
                var paint = Outdoor.Paint(colors[n % 2], 0.35f);
                var rotation = Quaternion.Euler(0f, yaw, 0f);
                Outdoor.Solid("Barrier", Neon.Cube, paint, transform, at, new Vector3(width, 0.7f, 0.06f), rotation);
                var face = Outdoor.Solid("Barrier Face", Neon.Quad, paint, transform, at + rotation * new Vector3(0f, 0f, -0.035f), new Vector3(width, 0.7f, 1f), rotation, false);
                Arena.Label(face.transform, names[n % names.Length], Look.Heavy, 0.016f, Color.white);
                n++;
            }
            for (int i = 0; i < 3; i++)
                Board(new Vector3(-halfX + (i + 0.5f) * (halfX * 2f / 3f), 0.35f, NetZ + halfZ), 0f, halfX * 2f / 3f - 0.04f);
            for (int i = 0; i < 4; i++)
            {
                float z = NetZ - halfZ + 1.6f + i * 2.4f;
                Board(new Vector3(-halfX, 0.35f, z), -90f, 2.36f);
                Board(new Vector3(halfX, 0.35f, z), 90f, 2.36f);
            }

            // The umpire's desk with a flip score board, to the right of the net.
            var desk = Outdoor.Paint(new Color(0.08f, 0.2f, 0.45f), 0.3f);
            Outdoor.Solid("Umpire Desk", Neon.Cube, desk, transform, new Vector3(2.35f, 0.4f, NetZ), new Vector3(0.6f, 0.8f, 0.9f));
            Outdoor.Solid("Umpire Top", Neon.Cube, edge, transform, new Vector3(2.35f, 0.81f, NetZ), new Vector3(0.66f, 0.03f, 0.96f));
            var flip = Outdoor.Paint(new Color(0.12f, 0.12f, 0.14f), 0.3f);
            Outdoor.Solid("Score Flip", Neon.Cube, flip, transform, new Vector3(2.35f, 0.97f, NetZ), new Vector3(0.12f, 0.3f, 0.6f), Quaternion.Euler(0f, 0f, -12f));
            foreach (float dz in new[] { -0.15f, 0.15f })
                Outdoor.Solid("Score Card", Neon.Cube, dz < 0f ? Outdoor.Paint(Look.Orange, 0.3f) : edge, transform, new Vector3(2.29f, 0.98f, NetZ + dz), new Vector3(0.02f, 0.22f, 0.24f), Quaternion.Euler(0f, 0f, -12f), false);
            var towel = Outdoor.Paint(new Color(0.2f, 0.6f, 0.5f), 0.1f);
            Outdoor.Solid("Towel Box", Neon.Cube, towel, transform, new Vector3(-2.6f, 0.3f, NetZ - 1.9f), new Vector3(0.35f, 0.6f, 0.35f));
        }

        protected override void OnRoundStart()
        {
            Returns = Topspins = Smashes = 0;
            _returnsBy[0] = _returnsBy[1] = 0;
            _ours = _theirs = _rally = _turn = 0;
            _state = State.Wait;
            _wait = 1.2f;
            _ball.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
            Tally();
        }

        void Tally()
        {
            string turn = PlayerCount > 1 ? $" · na redu: {NameOf(_turn)}" : "";
            _tally.text = $"{(PlayerCount > 1 ? "MI" : "TI")} {_ours} : {_theirs} ONA{turn}";
        }

        float Progress => Mathf.Clamp01(PlayTime / RoundLength);

        /// <summary>The opponent plays the ball: over the net, one bounce on the player's half, up to the player.</summary>
        void ToPlayer(Vector3 from)
        {
            var body = BodyOf(_turn);
            float centre = body.Visible ? body.Shoulders.x : 0f;
            float reach = Mathf.Lerp(0.25f, 0.55f, Progress);
            _from = from;
            float x = Mathf.Clamp(centre + Random.Range(-reach, reach), -0.9f, 0.9f);
            _bounce = new Vector3(Mathf.Lerp(from.x, x, 0.7f), TableTop + BallRadius, Random.Range(TableNear + 0.35f, TableNear + 0.9f));
            _to = new Vector3(x, Random.Range(0.95f, 1.25f), HitZ);
            float pace = Mathf.Lerp(1f, 1.35f, Progress) * Mathf.Sqrt(Prefs.Pace);
            _first = 0.55f / pace;
            _second = 0.35f / pace;
            _time = 0f;
            _bounced = false;
            _state = State.ToPlayer;
            _ball.gameObject.SetActive(true);
            _marker.gameObject.SetActive(true);
            _marker.position = _to;
            Neon.Tint(_markerMaterial, PlayerCount > 1 ? PlayersView.Colors[_turn] : Color.white, 1f);
            _miss = Mathf.Lerp(0.06f, 0.16f, Progress);
        }

        protected override void OnAnyFrame(float dt)
        {
            float goal = _state == State.ToThem ? _to.x : 0f;
            _rivalX = Mathf.MoveTowards(_rivalX, Mathf.Clamp(goal, -0.9f, 0.9f), dt * 2.2f);
            _rival.position = new Vector3(_rivalX, 0f, FarZ + 0.7f);
            _rivalBat.localPosition = new Vector3(0.3f, 1f, -0.35f);
            _rivalBat.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 3f) * 15f);
        }

        protected override void OnPlay(float dt)
        {
            switch (_state)
            {
                case State.Wait:
                    _wait -= dt;
                    if (_wait <= 0f)
                    {
                        _rally = 0;
                        ToPlayer(new Vector3(_rivalX, TableTop + 0.25f, FarZ + 0.1f));
                        ArcadeSfx.Play(ArcadeSfx.Click, 0.8f);
                    }
                    break;
                case State.ToPlayer:
                    Fly(dt);
                    float left = _first + _second - _time;
                    Neon.Tint(_markerMaterial, PlayerCount > 1 ? PlayersView.Colors[_turn] : Color.white, 0.4f + Mathf.Clamp01(1f - left / 0.5f) * 2f);
                    if (left < 0.25f && left > -0.12f && TryHit(left)) return;
                    if (left <= -0.12f) Point(false);
                    break;
                case State.ToThem:
                    Fly(dt);
                    if (_time >= _first + _second)
                    {
                        bool reached = Mathf.Abs(_rivalX - _to.x) < 0.5f && Random.value > _miss;
                        if (reached)
                        {
                            _rally++;
                            ArcadeSfx.Play(ArcadeSfx.Click, 0.8f);
                            ToPlayer(_ball.position);
                        }
                        else Point(true);
                    }
                    break;
            }
        }

        void Fly(float dt)
        {
            _time += dt;
            Vector3 p;
            if (_time < _first)
            {
                float k = _time / _first;
                p = Vector3.Lerp(_from, _bounce, k);
                p.y += Mathf.Sin(k * Mathf.PI) * 0.3f;
            }
            else
            {
                if (!_bounced)
                {
                    _bounced = true;
                    ArcadeSfx.Play(ArcadeSfx.Click, 0.6f, 0.85f);
                }
                float k = (_time - _first) / _second;
                p = Vector3.LerpUnclamped(_bounce, _to, k);
                p.y += Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * 0.18f;
            }
            _ball.position = p;
            bool overTable = Mathf.Abs(p.x) < HalfWidth && p.z > TableNear && p.z < FarZ;
            _shadow.gameObject.SetActive(overTable);
            _shadow.position = new Vector3(p.x, TableTop + 0.002f, p.z);
        }

        bool TryHit(float left)
        {
            // In doubles only the player whose turn it is may hit.
            for (int n = 0; n < PlayerCount; n++)
            {
                int p = PlayerCount > 1 ? _turn : 0;
                if (n > 0) break;
                var body = BodyOf(p);
                if (!body.Visible) return false;
                for (int side = 0; side < 2; side++)
                {
                    Vector3 hand = body.Hand(side);
                    Vector3 swing = body.HandSpeed(side);
                    float distance = Vector2.Distance(new Vector2(hand.x, hand.y), new Vector2(_to.x, _to.y));
                    if (distance > 0.38f || swing.magnitude < 1.2f && body.ForwardSpeed(side) < 0.8f) continue;
                    Return(p, swing, left, Backhand(body, side, hand, swing));
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A backhand when the stroke starts on the other side of the hips from the hand that plays it (research
        /// 23.12.): the hand's place a moment before the contact, worked back from its speed.
        /// </summary>
        static bool Backhand(BodySpace body, int side, Vector3 hand, Vector3 swing)
        {
            float start = hand.x - swing.x * StrokeLookBack - body.Hips.x;
            return start * (side == 1 ? 1f : -1f) < 0f;
        }

        /// <summary>Points per stroke and per point won (research 23.12.), the set to 11 with two clear.</summary>
        const int DrivePoints = 10, PushPoints = 12, TopspinPoints = 18, SmashPoints = 30, PointWon = 40, SetTo = 11;
        const float StrokeLookBack = 0.12f, PushSpeed = 1.6f;

        void Return(int p, Vector3 swing, float left, bool backhand)
        {
            Returns++;
            _returnsBy[p]++;
            _lastHitter = p;
            PoseRecorder.Action("hit");
            AddCombo(p);
            bool topspin = swing.y > 1f;
            bool smash = _to.y > 1.15f && swing.y < -1.2f;
            // A push: soft and forwards-down, the ball comes back slow and low.
            bool push = !smash && swing.magnitude < PushSpeed && swing.y < -0.3f;
            if (topspin) Topspins++;
            if (smash) Smashes++;
            float aim = Mathf.Clamp(_ball.position.x + swing.x * 0.3f, -HalfWidth + 0.1f, HalfWidth - 0.1f);
            _from = _ball.position;
            _bounce = new Vector3(Mathf.Lerp(_from.x, aim, 0.8f), TableTop + BallRadius, FarZ - Random.Range(0.4f, 0.9f));
            _to = new Vector3(aim, 1f, FarZ + 0.35f);
            float speed = smash ? 1.7f : topspin ? 1.3f : push ? 0.85f : 1f;
            _first = 0.5f / speed;
            _second = 0.3f / speed;
            _time = 0f;
            _bounced = false;
            _state = State.ToThem;
            _marker.gameObject.SetActive(false);
            _miss = smash ? 0.55f : topspin ? Mathf.Lerp(0.18f, 0.3f, Progress) : Mathf.Lerp(0.06f, 0.16f, Progress);
            int points = (smash ? SmashPoints : topspin ? TopspinPoints : push ? PushPoints : DrivePoints) + 2 * Mathf.Min(_rally, 8);
            string name = smash ? "SMEČ!" : topspin ? (backhand ? "BEKHEND TOPSPIN" : "TOPSPIN") : push ? "PIMPL" : backhand ? "BEKHEND" : "FORHEND";
            string call = $"{name} +{points}" + (_rally > 2 ? $"  ·  IZMJENA {_rally}" : "");
            AddScore(p, points, _ball.position + Vector3.up * 0.25f, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Orange, call);
            ArcadeSfx.Play(ArcadeSfx.Click, 1f, smash ? 0.8f : 1f);
            Burst(_ball.position, new Color(1f, 0.8f, 0.5f), smash ? 26 : 14, 2.5f, 0.04f);
            if (PlayerCount > 1) _turn = 1 - _turn;
            Tally();
        }

        void Point(bool ours)
        {
            _state = State.Wait;
            _wait = 1.1f;
            _marker.gameObject.SetActive(false);
            _ball.gameObject.SetActive(false);
            if (ours)
            {
                _ours++;
                AddScore(_lastHitter, PointWon, new Vector3(0f, 1.6f, 2f), Look.Green, PlayerCount > 1 ? $"POEN: {NameOf(_lastHitter)}! +{PointWon}" : $"POEN! +{PointWon}");
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.6f);
            }
            else
            {
                _theirs++;
                for (int p = 0; p < PlayerCount; p++) BreakCombo(p);
                Popup("POEN ZA NJU", new Vector3(0f, 1.5f, 1.5f), Look.Coral, 56, 1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.5f);
            }
            Tally();
            // A real set: to 11, two clear.
            if (Mathf.Max(_ours, _theirs) >= SetTo && Mathf.Abs(_ours - _theirs) >= 2)
            {
                Popup(_ours > _theirs ? "SET JE VAŠ!" : "SET JE NJEZIN", new Vector3(0f, 1.6f, 2f), _ours > _theirs ? Look.Green : Look.Coral, 70, 1.6f);
                FinishRound();
            }
        }

        protected override void OnRoundEnd()
        {
            _ball.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
        }

        protected override string ResultText(bool record, int best) =>
            $"{FinalScore}|Poeni {_ours} : {_theirs} · topspin {Topspins} · smeč {Smashes}" + (record ? "  ·  NOVI REKORD!" : $"  ·  Rekord: {best}");

        protected override string TwoPlayerResult()
        {
            string team = _ours > _theirs ? "PAR POBJEĐUJE!" : _ours == _theirs ? "NERIJEŠENO!" : "ONA POBJEĐUJE";
            int winner = Winner();
            return $"{team} {_ours} : {_theirs}|{NameOf(0)}: {PlayerScores[0]}   ·   {NameOf(1)}: {PlayerScores[1]}" + (winner >= 0 ? $"   ·   najbolji: {NameOf(winner)}" : "");
        }

        // ---------- The simulated players: wait beside the ball, then swing through it, sometimes upwards ----------

        Vector3? Hand(int p, BodySpace body, int side)
        {
            if (_state != State.ToPlayer || (PlayerCount > 1 && p != _turn) || side != 1) return null;
            float left = _first + _second - _time;
            bool up = Returns % 3 == 2;
            if (left > 0.22f) return _to + new Vector3(-0.35f, up ? -0.3f : 0f, 0f);
            return _to + new Vector3(0.35f, up ? 0.3f : 0f, 0f);
        }

        float? Step(int p) => _state == State.ToPlayer && (PlayerCount < 2 || p == _turn) ? _to.x - 0.25f : (float?)null;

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
                BotDriver.Drive(simulators[p], side => Hand(player, body, side), Step(player), 0f, null, p == 0 ? -0.6f : 0.6f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: returns {Returns} ({_returnsBy[0]}/{_returnsBy[1]}), topspin {Topspins}, smashes {Smashes}, points {_ours} : {_theirs}";
            bool ok = Returns >= 8 && Returns >= _theirs * 2;
            if (PlayerCount > 1) ok &= _returnsBy[0] >= 3 && _returnsBy[1] >= 3;
            return ok;
        }
    }
}
