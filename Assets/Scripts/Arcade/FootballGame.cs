using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Nogometni izazov: a penalty shootout against a rival team, five each and then sudden death, as in a real match.
    /// Alone the player shoots and keeps in turn; two players shoot in turn against each other.
    /// Penalties on a small goal. First the player KICKS: a real kick with either leg (the foot
    /// swings up fast); the side the foot swings to aims the shot, and a higher kick lifts it. A keeper guesses and
    /// dives. Then the player is the KEEPER: a shooter runs up and kicks, and the player steps and reaches with a hand
    /// (or a foot for a low ball) to where the ball comes. Goals and saves are points. For two the players take turns
    /// (kick, kick, ..., then keep, keep, ...); the one with more goals and saves wins.
    /// </summary>
    public sealed class FootballGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        /// <summary>When keeping: the goal line this far behind the player, the shooter's spot this far in front.</summary>
        const float KeeperGap = 0.4f, ShotZ = 9.6f;
        const float GoalZ = 11f, HalfWidth = 1.9f, Height = 2f, SpotZ = 0.6f, KickRise = 0.22f, KickSpeed = 1.1f, Reach = 0.45f;

        enum Ball { Ready, Flight, After }

        protected override string Title => "NOGOMETNI IZAZOV";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override bool HandsUpWanted => _keeping;
        protected override string HowTo =>
            "Raspucavanje: pet penala svaki, pa do prve razlike.\nPUCAŠ: udari nogom prema TV-u, zamah u stranu bira kut.\nBRANIŠ: zakorači i ispruži ruku gdje lopta ide!";
        protected override Color Accent => Look.Green;
        protected override float RoundSeconds => 600f;
        protected override bool Timed => false;
        protected override string RivalLine => $"{Rivals.Name("Nogomet", false)}  ·  {Rivals.Line("Nogomet")}";
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Pitch);

        Transform _ball, _shadow, _target, _field;
        Material _targetMaterial;
        Runner _keeper, _shooter;
        Ball _step;
        bool _keeping;
        int _turn, _turns = 10, _player;
        /// <summary>The shootout: goals and penalties taken by side 0 (the player, or player 1) and side 1 (the rivals, or player 2).</summary>
        readonly int[] _score = new int[2], _taken = new int[2];
        readonly System.Collections.Generic.List<bool>[] _marks = { new System.Collections.Generic.List<bool>(), new System.Collections.Generic.List<bool>() };
        float Skill => Rivals.Skill("Nogomet");
        string Them => PlayerCount > 1 ? NameOf(1) : Rivals.Name("Nogomet", false);
        float _wait, _flight, _duration, _keeperX, _dive, _diveDir, _runUp;
        Vector3 _from, _to;
        bool _saved, _scored;
        readonly float[] _home = new float[2], _standAnkle = { 0.08f, 0.08f };
        readonly int[] _goals = new int[2], _saves = new int[2], _kicks = new int[2], _shots = new int[2];
        Text _info;

        public int Goals => _goals[0] + _goals[1];
        public int Saves => _saves[0] + _saves[1];

        protected override void Build()
        {
            var white = Outdoor.Paint(Color.white, 0.4f);
            // The pitch and the goal turn round when the player keeps: then the goal is behind them.
            _field = new GameObject("Field").transform;
            _field.SetParent(transform, false);
            var transformRoot = _field;
            // The pitch: stripes of mown grass, the box lines, the spot, a goal with a net.
            var light = Props.Ground("leafy_grass", new Vector2(14f, 2f), 1.6f, new Color(0.62f, 0.98f, 0.5f)) ?? Outdoor.Paint(new Color(0.36f, 0.68f, 0.3f), 0.1f);
            var dark = Props.Ground("leafy_grass", new Vector2(14f, 2f), 1.6f, new Color(0.46f, 0.78f, 0.38f)) ?? Outdoor.Paint(new Color(0.3f, 0.6f, 0.26f), 0.1f);
            for (int i = 0; i < 8; i++)
                Outdoor.Solid("Stripe", Neon.Quad, i % 2 == 0 ? light : dark, transformRoot, new Vector3(0f, 0.006f, -3f + i * 2f), new Vector3(14f, 2f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            Outdoor.Solid("Box Line", Neon.Cube, white, transformRoot, new Vector3(0f, 0.01f, GoalZ - 4f), new Vector3(9f, 0.01f, 0.08f), null, false);
            Outdoor.Solid("Goal Line", Neon.Cube, white, transformRoot, new Vector3(0f, 0.01f, GoalZ), new Vector3(12f, 0.01f, 0.08f), null, false);
            Outdoor.Solid("Spot", Neon.Cylinder, white, transformRoot, new Vector3(0f, 0.012f, SpotZ), new Vector3(0.22f, 0.005f, 0.22f), null, false);
            foreach (float x in new[] { -HalfWidth - 0.06f, HalfWidth + 0.06f })
                Outdoor.Solid("Post", Neon.Cylinder, white, transformRoot, new Vector3(x, Height * 0.5f, GoalZ), new Vector3(0.12f, Height * 0.5f + 0.06f, 0.12f));
            Outdoor.Solid("Crossbar", Neon.Cylinder, white, transformRoot, new Vector3(0f, Height + 0.06f, GoalZ), new Vector3(0.12f, HalfWidth + 0.12f, 0.12f), Quaternion.Euler(0f, 0f, 90f));
            var net = Neon.Fade(new Color(1f, 1f, 1f, 0.5f), Neon.Grid(30, 14));
            var back = Neon.Shape("Net Back", Neon.Quad, net, transformRoot).transform;
            back.localPosition = new Vector3(0f, Height * 0.5f, GoalZ + 1.2f);
            back.localScale = new Vector3(HalfWidth * 2f, Height, 1f);
            foreach (float x in new[] { -HalfWidth, HalfWidth })
            {
                var side = Neon.Shape("Net Side", Neon.Quad, net, transformRoot).transform;
                side.localPosition = new Vector3(x, Height * 0.5f, GoalZ + 0.6f);
                side.localRotation = Quaternion.Euler(0f, 90f, 0f);
                side.localScale = new Vector3(1.2f, Height, 1f);
            }
            _ball = Outdoor.Solid("Ball", Neon.Sphere, Outdoor.Painted(BallTexture(), Color.white, 0.4f), transform, Vector3.zero, Vector3.one * 0.22f).transform;
            _shadow = Neon.Shape("Ball Shadow", Neon.Quad, Neon.Fade(new Color(0.05f, 0.15f, 0.05f, 0.4f), Neon.Dot), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _shadow.localScale = Vector3.one * 0.35f;
            _targetMaterial = Neon.Additive(Color.white, 1f, Texture2D.whiteTexture);
            _target = Neon.Shape("Target", Neon.ThinRing, _targetMaterial, transform).transform;
            _target.localScale = Vector3.one * 0.5f;

            _keeper = Runner.Wrap("Keeper", transform, Opponent(1), Outdoor.Glass(new Color(1f, 0.85f, 0.4f), 0.5f, 0.5f), Outdoor.Glass(new Color(1f, 0.75f, 0.1f), 0.6f, 0.5f));
            _keeper.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            _shooter = Runner.Wrap("Shooter", transform, Opponent(2), Outdoor.Glass(new Color(1f, 0.6f, 0.5f), 0.5f, 0.5f), Outdoor.Glass(new Color(0.9f, 0.25f, 0.25f), 0.6f, 0.5f));
            _shooter.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            var pill = Look.HudPill(ScreenRoot, "Info", 26f);
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(1000f, 60f));
            _info = Look.Text(pill.transform, "", 28, Color.white);
            UiKit.Fill(_info.rectTransform);
            Cameras();
        }

        void Cameras()
        {
            // Kicking: behind the kicker. Keeping: behind the goal, over the keeper's shoulders.
            if (_keeping)
            {
                // The goal behind the keeper: the field turned round so its goal line is just behind the player.
                _field.localRotation = Quaternion.Euler(0f, 180f, 0f);
                _field.localPosition = new Vector3(0f, 0f, GoalZ - KeeperGap);
                PlaceCamera(new Vector3(0f, 2.2f, -4.4f), new Vector3(0f, 1.1f, 4f));
            }
            else
            {
                _field.localRotation = Quaternion.identity;
                _field.localPosition = Vector3.zero;
                PlaceCamera(new Vector3(0f, 1.9f, -3.6f), new Vector3(0f, 1f, GoalZ));
            }
        }

        protected override void OnRoundStart()
        {
            Replay.Track(_ball);
            Replay.Track(_shadow);
            for (int p = 0; p < 2; p++)
            {
                _goals[p] = _saves[p] = _kicks[p] = _shots[p] = 0;
                var body = BodyOf(p);
                if (body != null && body.Visible)
                {
                    _home[p] = body.Hips.x;
                    _standAnkle[p] = Mathf.Min(body.Joint(BodySpace.LeftAnkle).y, body.Joint(BodySpace.RightAnkle).y);
                }
            }
            _turn = 0;
            _keeping = false;
            _score[0] = _score[1] = _taken[0] = _taken[1] = 0;
            _marks[0].Clear();
            _marks[1].Clear();
            FileLog.Write($"[Football] Shootout: {(PlayerCount > 1 ? "two players" : $"against {Them}, skill {Skill:0.00}")}");
            Cameras();
            NewTurn();
        }

        void NewTurn()
        {
            _player = PlayerCount > 1 ? _turn % 2 : 0;
            // Alone: shoot, then keep against their shooter, in turn.
            _keeping = PlayerCount < 2 && _turn % 2 == 1;
            Cameras();
            _step = Ball.Ready;
            _wait = 7f;
            _saved = _scored = false;
            _dive = 0f;
            _runUp = 0f;
            _keeperX = 0f;
            _ball.position = _keeping ? new Vector3(0f, 0.11f, ShotZ) : new Vector3(0f, 0.11f, SpotZ);
            _target.gameObject.SetActive(false);
            if (_keeping)
            {
                // The shooter picks a spot; a ring shows it a moment before the kick, smaller as the game goes on.
                // Better shooters go for the corners.
                float wide = Mathf.Lerp(Random.Range(0f, 1f), Random.Range(0.65f, 1f), Skill);
                _to = new Vector3((Random.value < 0.5f ? -1f : 1f) * wide * (HalfWidth - 0.3f), Random.value < Skill * 0.6f ? Random.Range(Height - 0.7f, Height - 0.3f) : Random.Range(0.25f, Height - 0.3f), 0.05f);
                _from = _ball.position;
                _wait = Random.Range(1.6f, 2.6f);
            }
            ArcadeSfx.Play(ArcadeSfx.Whistle, 0.4f);
            string who = PlayerCount > 1 ? $"{NameOf(_player)}: " : "";
            ShowBanner(_keeping ? $"{who}BRANI!" : $"{who}PUCAJ!", PlayerCount > 1 ? PlayersView.Colors[_player] : Look.Green, 1.2f);
            Info();
        }

        protected override void OnPlay(float dt)
        {
            switch (_step)
            {
                case Ball.Ready:
                    if (_keeping) Shoot(dt);
                    else WaitForKick(dt);
                    break;
                case Ball.Flight:
                    Fly(dt);
                    break;
                default:
                    _wait -= dt;
                    if (_wait <= 0f) NextTurn();
                    break;
            }
            UpdatePeople(dt);
        }

        void NextTurn()
        {
            _turn++;
            if (Decided())
            {
                int won = _score[0] > _score[1] ? 0 : 1;
                if (PlayerCount < 2) { _rivalNote = Rivals.Book("Nogomet", won == 0, false); if (won == 0) AddPoints(0, 300); }
                FileLog.Write($"[Football] Shootout over: {_score[0]}:{_score[1]} after {_taken[0]}:{_taken[1]} penalties");
                FinishRound();
                return;
            }
            if (_taken[0] == 5 && _taken[1] == 5 && _turn == 10) ShowBanner("PRODUŽECI: DO PRVE RAZLIKE", Look.Orange, 1.6f);
            NewTurn();
        }

        string _rivalNote = "";

        /// <summary>Nobody can catch up any more; after five each, the first pair that differs ends it.</summary>
        bool Decided()
        {
            int a = _taken[0], b = _taken[1];
            if (a != b) return a <= 5 && b <= 5 && (_score[0] + 5 - a < _score[1] || _score[1] + 5 - b < _score[0]);
            return (a >= 5 && _score[0] != _score[1]) || a >= 12 || (a < 5 && (_score[0] + 5 - a < _score[1] || _score[1] + 5 - b < _score[0]));
        }

        void Mark(int side, bool goal)
        {
            _taken[side]++;
            if (goal) _score[side]++;
            _marks[side].Add(goal);
        }

        // ---------- Kicking ----------

        void WaitForKick(float dt)
        {
            _wait -= dt;
            var body = BodyOf(_player);
            if (body.Visible && body.Frame != _frame[_player])
            {
                _frame[_player] = body.Frame;
                for (int side = 0; side < 2; side++)
                {
                    int ankle = side == 0 ? BodySpace.LeftAnkle : BodySpace.RightAnkle;
                    Vector3 at = body.Joint(ankle), was = _ankle[_player, side];
                    _ankle[_player, side] = at;
                    float rise = at.y - _standAnkle[_player];
                    Vector3 velocity = (at - was) / Mathf.Max(body.FrameTime, 0.01f);
                    if (was != Vector3.zero && rise > KickRise && velocity.magnitude > KickSpeed)
                    {
                        Kick(body, side, at, rise, velocity);
                        return;
                    }
                }
            }
            if (_wait <= 0f)
            {
                Popup("PREKASNO!", new Vector3(0f, 1.8f, 3f), Look.Coral, 70, 1.1f);
                _kicks[_player]++;
                Mark(_player, false);
                _step = Ball.After;
                _wait = 1f;
            }
        }

        readonly Vector3[,] _ankle = new Vector3[2, 2];
        readonly int[] _frame = new int[2];

        void Kick(BodySpace body, int side, Vector3 ankle, float rise, Vector3 velocity)
        {
            float speed = velocity.magnitude;
            _kicks[_player]++;
            PoseRecorder.Action("kick");
            // Aim: where the foot swings across the body, and how high it comes up.
            float across = (ankle.x - body.Hips.x) * 2.2f + velocity.x * 0.08f;
            float x = Mathf.Clamp(across * HalfWidth, -HalfWidth - 0.4f, HalfWidth + 0.4f);
            float y = Mathf.Clamp(0.15f + (rise - KickRise) * 1.6f, 0.15f, Height + 0.4f);
            _from = _ball.position;
            _to = new Vector3(x, y, GoalZ + 0.05f);
            _duration = Mathf.Lerp(0.85f, 0.5f, Mathf.Clamp01((speed - KickSpeed) / 3f));
            _flight = 0f;
            _step = Ball.Flight;
            // The keeper guesses: right more often when the shot goes right, a little better as the game goes on.
            bool reads = Random.value < Mathf.Lerp(0.22f, 0.62f, Skill);
            _diveDir = reads ? Mathf.Sign(x + 0.001f) : Random.value < 0.5f ? -1f : 1f;
            if (Mathf.Abs(x) < 0.5f && Random.value < 0.3f) _diveDir = 0f;
            ArcadeSfx.Play(ArcadeSfx.Kick, 1f, 1.1f);
            FileLog.Write($"[Football] P{_player + 1} kick with the {(side == 0 ? "left" : "right")} leg: rise {rise:0.00} m, speed {speed:0.0} m/s, to ({x:0.00}, {y:0.00})");
        }

        // ---------- Keeping ----------

        void Shoot(float dt)
        {
            _wait -= dt;
            _runUp = Mathf.Clamp01(1f - _wait / 1.6f);
            // The ring shows where the ball will go from a second before the kick.
            bool show = _wait < Mathf.Lerp(1.35f, 0.6f, Skill);
            _target.gameObject.SetActive(show);
            _target.position = new Vector3(_to.x, _to.y, 0.1f);
            _target.localScale = Vector3.one * Mathf.Lerp(0.8f, 0.45f, Mathf.Clamp01(1f - _wait));
            if (_wait > 0f) return;
            _from = _ball.position;
            _duration = Mathf.Lerp(1.05f, 0.62f, Skill);
            _flight = 0f;
            _shots[_player]++;
            _step = Ball.Flight;
            ArcadeSfx.Play(ArcadeSfx.Kick, 1f);
        }

        void Fly(float dt)
        {
            _flight += dt;
            float k = Mathf.Clamp01(_flight / _duration);
            var p = Vector3.Lerp(_from, _to, k);
            p.y += Mathf.Sin(k * Mathf.PI) * 0.4f * (1f - _to.y / 3f);
            _ball.position = p;
            _ball.Rotate(dt * 720f, 0f, dt * 200f, Space.Self);
            _shadow.position = new Vector3(p.x, 0.02f, p.z);
            if (!_keeping)
            {
                // The keeper dives after a short reaction.
                if (_flight > Mathf.Lerp(0.22f, 0.1f, Skill)) _dive = Mathf.MoveTowards(_dive, 1f, dt * Mathf.Lerp(2.6f, 4.6f, Skill));
                if (k >= 1f) Judge(KeeperReaches(_to));
                return;
            }
            if (k > 0.82f && !_saved && PlayerSaves()) return;
            if (k >= 1f) Judge(false);
        }

        bool KeeperReaches(Vector3 ball)
        {
            // The keeper reaches about a metre to a side: a shot near a post or under the bar beats even a good dive.
            Vector3 keeper = new Vector3(_keeperX + _diveDir * 0.95f * _dive, _diveDir == 0f ? 1.2f : 0.65f + 0.35f * (1f - _dive), GoalZ);
            if (Mathf.Abs(ball.x) > HalfWidth + 0.05f || ball.y > Height + 0.05f) return false;
            float dx = Mathf.Abs(ball.x - keeper.x), dy = Mathf.Abs(ball.y - keeper.y);
            return dx < 0.5f && dy < 0.55f || _diveDir == 0f && dx < 0.4f && ball.y < 1.9f;
        }

        bool PlayerSaves()
        {
            var body = BodyOf(_player);
            if (!body.Visible) return false;
            // The keeper's hands and feet in the goal: the player's spot in the room is the middle of the goal.
            float shift = -_home[_player];
            foreach (int joint in new[] { BodySpace.LeftWrist, BodySpace.RightWrist, BodySpace.LeftIndex, BodySpace.RightIndex, BodySpace.LeftFoot, BodySpace.RightFoot })
            {
                Vector3 j = body.Joint(joint);
                var at = new Vector2(j.x + shift, j.y);
                if (Vector2.Distance(at, new Vector2(_ball.position.x, _ball.position.y)) < Reach)
                {
                    _saved = true;
                    Judge(true);
                    return true;
                }
            }
            return false;
        }

        void Judge(bool stopped)
        {
            _step = Ball.After;
            _wait = 1.8f;
            var color = PlayerCount > 1 ? PlayersView.Colors[_player] : Look.Yellow;
            Vector3 at = new Vector3(_ball.position.x, 2.4f, _keeping ? 1.5f : 6f);
            if (!_keeping)
            {
                bool inside = Mathf.Abs(_to.x) < HalfWidth && _to.y < Height;
                Mark(_player, inside && !stopped);
                if (!inside)
                {
                    Popup(_to.y >= Height ? "PREKO GOLA" : "PORED GOLA", at, Look.Coral, 70, 1.1f);
                    ArcadeSfx.Play(ArcadeSfx.Bad, 0.5f);
                }
                else if (stopped)
                {
                    Popup("OBRANA!", at, Look.Coral, 80, 1.1f);
                    ArcadeSfx.Play(ArcadeSfx.Thud, 0.8f);
                    _ball.position += Vector3.back * 0.6f;
                }
                else
                {
                    _goals[_player]++;
                    _scored = true;
                    bool corner = Mathf.Abs(_to.x) > HalfWidth - 0.5f || _to.y > Height - 0.5f;
                    int points = corner ? 150 : 100;
                    AddScore(_player, points, at, color, corner ? $"GOL U KUT! +{points}" : $"GOOOL! +{points}");
                    Replay.Mark(new Vector3(_to.x * 0.5f, 0f, _to.z - 2f), corner ? "GOL U KUT" : "GOL", corner ? 2f : 1.5f);
                    ArcadeSfx.Play(ArcadeSfx.Cheer, 0.8f);
                    ArcadeSfx.Play(ArcadeSfx.Combo, 0.6f);
                    Burst(_to, color, 40, 3f);
                }
            }
            else if (stopped)
            {
                Mark(1, false);
                _saves[_player]++;
                AddScore(_player, 120, at, color, "OBRANA! +120");
                Replay.Mark(new Vector3(_to.x * 0.5f, 0f, _to.z - 1f), "OBRANA", 2f);
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.7f);
                Sparks.Burst(_ball.position, Color.white, 30, 3f, 0.06f);
                Shake(0.05f);
                _ball.position += Vector3.forward * 0.8f;
            }
            else
            {
                Mark(1, true);
                Popup("GOL ZA NJIH", at, Look.Coral, 70, 1.1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
            }
            _target.gameObject.SetActive(false);
            Info();
        }

        // ---------- People ----------

        void UpdatePeople(float dt)
        {
            for (int p = 0; p < 2; p++)
            {
                var avatar = AvatarOf(p);
                if (avatar == null) continue;
                bool active = p == _player || PlayerCount < 2;
                // The one waiting for their turn watches from the side.
                Vector3 spot = _keeping ? Vector3.zero : new Vector3(0f, 0f, SpotZ - 0.5f);
                if (!active) spot = new Vector3(p == 0 ? -3.4f : 3.4f, 0f, _keeping ? -1f : 1.5f);
                avatar.offset = spot + new Vector3(-_home[p], 0f, 0f);
            }
            // The keeper in goal when the player kicks; the shooter at the spot when the player keeps.
            _keeper.gameObject.SetActive(!_keeping);
            _shooter.gameObject.SetActive(_keeping);
            if (!_keeping)
            {
                float lean = _diveDir * _dive;
                _keeper.transform.position = new Vector3(_keeperX + _diveDir * 1f * _dive, 0.4f * Mathf.Sin(_dive * Mathf.PI) * Mathf.Abs(_diveDir), GoalZ - 0.2f);
                _keeper.transform.rotation = Quaternion.Euler(0f, 180f, lean * 70f);
                if (_step == Ball.Ready) _keeper.Pose(15f, 30f, 60f + Mathf.Sin(Time.time * 4f) * 10f);
                else _keeper.Pose(10f, 10f, 170f);
            }
            else
            {
                float z = Mathf.Lerp(ShotZ + 3.4f, ShotZ + 0.4f, _runUp);
                _shooter.transform.position = new Vector3(-0.5f, 0f, z);
                if (_step == Ball.Ready && _runUp > 0f && _runUp < 1f) _shooter.Run(5f, dt);
                else _shooter.Pose(_step == Ball.Flight ? 60f : 0f, 0f, 30f);
            }
        }

        void Info()
        {
            string Dots(int side) { var s = ""; for (int i = 0; i < Mathf.Max(5, _marks[side].Count); i++) s += i < _marks[side].Count ? _marks[side][i] ? "<color=#3DDC84>●</color>" : "<color=#FF6B5B>●</color>" : "○"; return s; }
            _info.supportRichText = true;
            _info.text = $"{NameOf(0)} {Dots(0)}  <b>{_score[0]} : {_score[1]}</b>  {Dots(1)} {Them}";
        }

        protected override string ResultText(bool record, int best) =>
            $"{(_score[0] > _score[1] ? "POBJEDA" : "PORAZ")} {_score[0]}:{_score[1]}|na penale protiv {Them}  ·  golovi {_goals[0]}/{_kicks[0]}, obrane {_saves[0]}/{_shots[0]}{(_rivalNote != "" ? $"\n{_rivalNote}" : "")}";

        protected override int Winner() => _score[0] > _score[1] ? 0 : _score[1] > _score[0] ? 1 : -1;

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return $"{(winner < 0 ? "NERIJEŠENO" : $"POBJEDA: {NameOf(winner)}!")}|na penale {_score[0]} : {_score[1]}";
        }

        static Texture2D _ballTexture;

        /// <summary>A white ball with dark patches.</summary>
        static Texture2D BallTexture()
        {
            if (_ballTexture != null) return _ballTexture;
            const int size = 128;
            _ballTexture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * 5f, v = y / (float)size * 3f;
                    float cx = Mathf.Repeat(u + (Mathf.FloorToInt(v) % 2) * 0.5f, 1f) - 0.5f, cy = Mathf.Repeat(v, 1f) - 0.5f;
                    pixels[y * size + x] = cx * cx + cy * cy < 0.06f ? new Color32(30, 30, 38, 255) : new Color32(245, 245, 245, 255);
                }
            _ballTexture.SetPixels32(pixels);
            _ballTexture.Apply(true);
            _ballTexture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _ballTexture;
        }

        // ---------- The simulated players: kick to a corner; as keeper, step and reach to the ring ----------

        float _botKickAt = -1f;
        int _botTurn = -1;

        Vector3? Leg(int p, int side)
        {
            if (Current != Phase.Play || _keeping || _step != Ball.Ready || p != _player) return null;
            if (_botTurn != _turn) { _botTurn = _turn; _botKickAt = Time.time + Random.Range(1f, 2.5f); }
            if (Time.time < _botKickAt || side != (_turn % 2 == 0 ? 1 : 0)) return null;
            // A swing forward and up, a little across to pick a side.
            return new Vector3(side == 1 ? 0.43f : -0.43f, -0.35f, -0.8f);
        }

        Vector3? Hand(int p, BodySpace body, int side)
        {
            if (Current != Phase.Play || !_keeping || p != _player || !_target.gameObject.activeSelf && _step != Ball.Flight) return null;
            if ((_to.x > body.Shoulders.x - _home[p]) != (side == 1)) return null;
            return new Vector3(_to.x + _home[p], _to.y, 0.3f);
        }

        float? Step(int p)
        {
            if (Current != Phase.Play || !_keeping || p != _player) return null;
            return Mathf.Clamp(_to.x * 0.6f + _home[p], _home[p] - 1.2f, _home[p] + 1.2f);
        }

        public Vector3? BotLeg(int side) => Leg(0, side);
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
                BotDriver.Drive(simulators[p], side => Hand(player, body, side), Step(player), 0f, side => Leg(player, side), _home[p]);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: " + string.Join("; ", System.Array.ConvertAll(new[] { 0, 1 }, p =>
                p < PlayerCount ? $"P{p + 1} goals {_goals[p]}/{_kicks[p]}, saves {_saves[p]}/{_shots[p]}" : "")).TrimEnd(' ', ';');
            bool ok = true;
            // For two the shootout may end after three kicks each, so one player may miss them all by chance.
            for (int p = 0; p < PlayerCount; p++) ok &= _kicks[p] >= 2 && (PlayerCount > 1 || _goals[p] >= 1 && _saves[p] >= 1 && _shots[p] >= 2);
            if (PlayerCount > 1) ok &= _goals[0] + _goals[1] >= 2;
            return ok;
        }
    }
}
