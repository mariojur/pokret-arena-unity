using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Tenis: a real match on a real-size court, 15-30-40, games, a short set. Alone against a rival who runs, reads the
    /// court and can win (<see cref="TennisBrain"/>); two players against each other on a split screen, each behind
    /// their own player. The player's steps to the side carry them across the court, and their swing is the shot:
    /// early goes across, late down the line, upwards a lob, downwards a slice, fast a hard ball; far too early flies
    /// wide and far too late ends in the net. A serve is a raised hand (the toss) and a swing down at the ball.
    /// </summary>
    public sealed class TennisGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float TossGravity = 6f, TossUp = 4f, TossFrom = 1.7f, TossIdeal = 0.95f, ServeClock = 9f, FinaleSeconds = 4f, BallSize = 0.19f;

        protected override string Title => "TENIS";
        protected override bool TwoPlayers => true;
        protected override bool Timed => false;
        protected override bool HandsUpWanted => _state == State.Serve;
        protected override float RoundSeconds => 600f;
        protected override string HowTo =>
            "Pravi meč: 15, 30, 40, gem. Korakni lijevo ili desno i tvoj igrač trči.\nZamahni kad loptica dođe: ranije ide dijagonalno, kasnije uz liniju. Zamah prema gore je lob.\nSERVIS: digni ruku, loptica poleti, zamahni prema dolje.";
        protected override string RivalLine => $"{Rivals.Name("Tenis", true)}  ·  {Rivals.Line("Tenis")}";
        protected override Color Accent => Look.Green;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Court);

        enum State { Serve, Toss, Rally, Point, Over }
        enum Fate { In, Net, Out }

        readonly TennisAthlete[] _sides = new TennisAthlete[2];
        TennisBrain _brain;
        PoseCharacter _rival;
        PoseCharacter[] _people;
        readonly Transform[,] _rackets = new Transform[2, 2];
        Transform _rivalRacket;

        Transform _ball, _shadow, _marker;
        Material _markerMaterial;
        TrailRenderer _trail;
        Camera _second;

        State _state;
        Fate _fate;
        BallFlight _flight;
        float _clock, _stateAt, _meet, _handUpFor;
        int _server, _hitter, _rally, _serveTry, _tosses, _gamesToWin = 3, _longest, _winner = -1;
        bool _bounced, _serving, _netted, _earned;
        Vector3 _contact, _ballNow, _fallSpeed;
        string _rivalNote = "";

        // A swing seen before the ball is there waits for it.
        readonly bool[] _pending = new bool[2];
        readonly float[] _pendingTiming = new float[2], _hitAt = { -9f, -9f };
        readonly Move[] _pendingMove = new Move[2];
        readonly Vector3[] _hitPoint = new Vector3[2];
        readonly int[] _swingCursor = new int[2], _throwCursor = new int[2];

        Text _scoreText;
        // The broadcast score panel: a row per player with a picture of the face, the name, games and points.
        readonly RawImage[] _faces = new RawImage[2];
        readonly RenderTexture[] _faceTextures = new RenderTexture[2];
        readonly Text[] _rowNames = new Text[2], _rowGames = new Text[2], _rowPoints = new Text[2];
        readonly Image[] _serveDots = new Image[2];
        bool _facesTaken;
        readonly Text[] _calls = new Text[2], _nameTags = new Text[2];
        readonly float[] _callUntil = new float[2];
        Image _divider;
        Vector3 _view, _viewAt;

        public bool Versus { get; private set; }
        float Since => _clock - _stateAt;
        /// <summary>+1 when served from the right of the middle mark (as the server sees it), -1 from the left.</summary>
        float ServeSide => (_sides[0].points + _sides[1].points) % 2 == 0 ? 1f : -1f;
        int Receiver => 1 - _hitter;

        protected override void Build()
        {
            TennisCourt.Build(Stage.transform);
            _people = new[] { Avatar.character, Avatar2 != null ? Avatar2.character : null };
            Avatar.enabled = false;
            if (Avatar2 != null) Avatar2.enabled = false;
            for (int p = 0; p < 2; p++)
                for (int side = 0; side < 2 && _people[p] != null; side++)
                {
                    _rackets[p, side] = PlayerAvatar.MakeRacket(PlayersView.Colors[p]);
                    HeldItem.Give(_people[p], side, _rackets[p, side]);
                }
            _rival = TakeCharacter("Opponent 1");
            if (_rival != null)
            {
                _rivalRacket = PlayerAvatar.MakeRacket(new Color(0.95f, 0.85f, 0.2f));
                HeldItem.Give(_rival, 1, _rivalRacket);
            }

            _ball = Neon.Shape("Ball", Neon.Sphere, Outdoor.Paint(new Color(0.82f, 0.95f, 0.18f), 0.2f), transform).transform;
            _ball.localScale = Vector3.one * BallSize;
            _trail = _ball.gameObject.AddComponent<TrailRenderer>();
            _trail.time = 0.35f;
            _trail.widthMultiplier = BallSize * 0.9f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            _trail.sharedMaterial = Neon.Particles(new Color(1f, 1f, 0.8f, 0.55f));
            _trail.sharedMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            _trail.colorGradient = new Gradient { alphaKeys = new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) } };
            _shadow = Neon.Shape("Ball Shadow", Neon.Quad, Neon.Fade(new Color(0.03f, 0.06f, 0.08f, 0.5f), Neon.Dot), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _markerMaterial = Neon.Fade(new Color(1f, 0.95f, 0.4f, 0.9f), Texture2D.whiteTexture);
            _marker = Neon.Shape("Landing", Neon.ThinRing, _markerMaterial, transform).transform;
            _marker.rotation = Quaternion.Euler(90f, 0f, 0f);

            // The second player's own camera, for the lower half of the screen.
            _second = new GameObject("Second Camera", typeof(Camera)).GetComponent<Camera>();
            _second.CopyFrom(Stage.View);
            var data = _second.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            _second.gameObject.SetActive(false);

            Screen_();
            _brain = new TennisBrain(1, Rivals.Skill("Tenis"));
            _sides[0] = new HumanTennis(0, Body);
            _sides[1] = _brain;
            HideBall();
            ShowPeople(false);
        }

        void Screen_()
        {
            var board = Look.HudPill(ScreenRoot, "Tennis Score", 22f);
            UiKit.Place(board.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -170f), new Vector2(560f, 152f));
            _scoreText = Look.Text(board.transform, "", 28, Color.white, TextAnchor.MiddleLeft);
            UiKit.Place(_scoreText.rectTransform, new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(10f, 10f));
            _scoreText.enabled = false;
            for (int p = 0; p < 2; p++)
            {
                float y = p == 0 ? 36f : -36f;
                var frame = Look.Image(board.transform, "Face Frame", null, PlayersView.Colors[p]);
                UiKit.Place(frame.rectTransform, new Vector2(0f, 0.5f), new Vector2(60f, y), new Vector2(64f, 64f));
                _faces[p] = new GameObject("Face", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                _faces[p].transform.SetParent(frame.transform, false);
                UiKit.Place(_faces[p].rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(58f, 58f));
                _faces[p].color = new Color(1f, 1f, 1f, 0f);
                _serveDots[p] = Look.Image(board.transform, "Serve", Look.Round, Look.Yellow, true);
                UiKit.Place(_serveDots[p].rectTransform, new Vector2(0f, 0.5f), new Vector2(108f, y), new Vector2(14f, 14f));
                _rowNames[p] = Look.Text(board.transform, "", 30, Color.white, TextAnchor.MiddleLeft);
                UiKit.Place(_rowNames[p].rectTransform, new Vector2(0f, 0.5f), new Vector2(240f, y), new Vector2(240f, 50f));
                var games = Look.Image(board.transform, "Games", null, new Color(1f, 1f, 1f, 0.12f));
                UiKit.Place(games.rectTransform, new Vector2(1f, 0.5f), new Vector2(-112f, y), new Vector2(56f, 58f));
                _rowGames[p] = Look.Text(games.transform, "", 34, Look.Yellow);
                UiKit.Fill(_rowGames[p].rectTransform);
                var points = Look.Image(board.transform, "Points", null, Look.Yellow);
                UiKit.Place(points.rectTransform, new Vector2(1f, 0.5f), new Vector2(-46f, y), new Vector2(66f, 58f));
                _rowPoints[p] = Look.Text(points.transform, "", 34, new Color(0.05f, 0.09f, 0.19f));
                UiKit.Fill(_rowPoints[p].rectTransform);
            }
            _divider = Look.Image(ScreenRoot, "Divider", UiKit.Rounded, new Color(0.02f, 0.1f, 0.09f, 1f));
            UiKit.Place(_divider.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000f, 10f));
            for (int p = 0; p < 2; p++)
            {
                _calls[p] = Look.Text(ScreenRoot, "", 64, Color.white);
                var outline = _calls[p].gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.03f, 0.2f, 0.17f, 0.9f);
                outline.effectDistance = new Vector2(4f, -4f);
                _nameTags[p] = Look.Text(ScreenRoot, "", 30, PlayersView.Colors[p], TextAnchor.MiddleRight);
                var edge = _nameTags[p].gameObject.AddComponent<Outline>();
                edge.effectColor = Color.white;
                edge.effectDistance = new Vector2(3f, -3f);
                UiKit.Place(_nameTags[p].rectTransform, new Vector2(1f, p == 0 ? 0.5f : 0f), new Vector2(-40f, 26f), new Vector2(500f, 44f));
            }
        }

        void ShowPeople(bool versus)
        {
            if (_people[1] != null) _people[1].gameObject.SetActive(versus);
            if (_rival != null) _rival.gameObject.SetActive(!versus);
            if (_rivalRacket != null) _rivalRacket.gameObject.SetActive(!versus);
            for (int p = 0; p < 2; p++) ShowRacket(p, versus || p == 0);
            // Player 1 above, player 2 below, each camera behind its own player.
            Stage.View.rect = versus ? new Rect(0f, 0.5f, 1f, 0.5f) : new Rect(0f, 0f, 1f, 1f);
            Stage.View.fieldOfView = versus ? 25f : 35f;
            _second.rect = new Rect(0f, 0f, 1f, 0.5f);
            _second.fieldOfView = 25f;
            _second.gameObject.SetActive(versus);
            _divider.gameObject.SetActive(versus);
            for (int p = 0; p < 2; p++)
            {
                _nameTags[p].text = versus ? NameOf(p) : "";
                UiKit.Place(_calls[p].rectTransform, new Vector2(0.5f, versus ? (p == 0 ? 0.75f : 0.25f) : 0.5f), new Vector2(0f, versus ? 60f : 150f), new Vector2(1500f, 90f));
            }
        }

        void ShowRacket(int p, bool on)
        {
            int hand = _sides[p] is HumanTennis h ? h.racketHand : 1;
            for (int side = 0; side < 2; side++) if (_rackets[p, side] != null) _rackets[p, side].gameObject.SetActive(on && side == hand);
        }

        protected override void OnPlayersChosen()
        {
            Versus = PlayerCount > 1;
            HidePlayerScores();
            ShowScorePanel(false);
            _sides[0] = new HumanTennis(0, BodyOf(0)) { name = NameOf(0), gain = Versus ? 5f : 4.5f };
            if (Versus) _sides[1] = new HumanTennis(1, BodyOf(1)) { name = NameOf(1), gain = 5f };
            else _sides[1] = _brain = new TennisBrain(1, Rivals.Skill("Tenis")) { name = Rivals.Name("Tenis", true) };
            ShowPeople(Versus);
        }

        protected override void OnRoundStart()
        {
            ArcadeSfx.Crowd(0.12f);
            _facesTaken = false;
            Replay.Track(_ball);
            Replay.Track(_shadow);
            _clock = 0f;
            _gamesToWin = Session.Current is Session.Mode.Party or Session.Mode.Tournament or Session.Mode.TimeAttack ? 2 : 3;
            foreach (var side in _sides) side.NewMatch();
            _server = Versus ? Random.Range(0, 2) : 0;
            _winner = -1;
            _longest = 0;
            _rivalNote = "";
            _brain.Celebrate(false);
            StartPoint();
            if (Versus) ShowBanner($"{_sides[0].name}  vs  {_sides[1].name}", Look.Green, 2.6f);
            else ShowBanner($"{_brain.name}\n<size=44>protivnica {Rivals.Index("Tenis") + 1} od {Rivals.Count}  ·  igra se do {_gamesToWin} gema</size>", Look.Green, 2.6f);
            FileLog.Write($"[Tennis] Match: {(Versus ? "two players" : $"{_brain.name}, skill {_brain.skill:0.00}")}, to {_gamesToWin} games, player {_server + 1} serves");
        }

        // ---------- The match ----------

        void StartPoint()
        {
            _serveTry = 0;
            StartServe();
        }

        void StartServe()
        {
            _tosses = 0;
            Go(State.Serve);
            _handUpFor = 0f;
            _rally = 0;
            _earned = false;
            _pending[0] = _pending[1] = false;
            for (int p = 0; p < 2; p++)
            {
                float x = ServeSide * (p == _server ? 0.9f : 2.7f);
                if (_sides[p] is HumanTennis h) h.startX = x;
            }
            HideBall();
            Refresh();
            if (_sides[_server] is HumanTennis) Call(_server, _serveTry == 0 ? "TVOJ SERVIS: digni ruku" : "DRUGI SERVIS: digni ruku", Look.Yellow, 60f, 48);
        }

        void Go(State state)
        {
            _state = state;
            _stateAt = _clock;
        }

        protected override void OnAnyFrame(float dt)
        {
            if (Paused) return;
            bool play = Current == Phase.Play;
            float t = _clock - _flight.start;
            for (int p = 0; p < 2; p++)
            {
                bool coming = play && _state == State.Rally && p == Receiver && _fate == Fate.In && t < _flight.Second;
                if (_sides[p] is HumanTennis h)
                    h.Move(_state != State.Rally && !(_state == State.Toss && p == _server), coming ? h.Local(_contact) : (Vector3?)null, dt);
                else
                {
                    float restX = _state == State.Rally ? -_sides[1 - p].at.x * 0.18f : ServeSide * (p == _server ? 0.9f : 2.7f);
                    _brain.Move(restX, _state == State.Rally ? -0.9f : p == _server ? -0.35f : -1.1f, coming ? _meet - t : 9f, dt);
                }
            }
            Show(dt);
            Cameras(dt);
            _scoreText.transform.parent.gameObject.SetActive(play);
            for (int p = 0; p < 2; p++) if (Time.time > _callUntil[p] && _calls[p].text != "") _calls[p].text = "";
        }

        protected override void OnPlay(float dt)
        {
            if (!_facesTaken) Refresh();
            _clock += dt;
            switch (_state)
            {
                case State.Serve: WaitForServe(dt); break;
                case State.Toss: Toss(); break;
                case State.Rally: Rally(dt); break;
                case State.Point:
                    Fall(dt);
                    if (Since > 1.9f) StartPoint();
                    break;
                case State.Over:
                    Fall(dt);
                    if (Since > FinaleSeconds) FinishRound();
                    break;
            }
        }

        void WaitForServe(float dt)
        {
            if (_sides[_server] is HumanTennis h)
            {
                bool up = h.body.Visible && Mathf.Max(h.body.Hand(0).y, h.body.Hand(1).y) > h.body.Head.y + 0.06f;
                _handUpFor = up && Since > 0.5f ? _handUpFor + dt : 0f;
                if (_handUpFor > 0.16f) { StartToss(); return; }
                if (Since > ServeClock) { Call(_server, "ISTEKLO VRIJEME", Look.Coral, 1.2f); Fault("too slow"); }
            }
            else if (Since > 1.5f)
            {
                _brain.ServeToss();
                StartToss();
            }
        }

        Vector3 TossAt(float t) => _sides[_server].World(_sides[_server].at + new Vector3(_sides[_server].racketHand == 1 ? 0.22f : -0.22f, TossFrom + TossUp * t - 0.5f * TossGravity * t * t, 0.4f));

        void StartToss()
        {
            Go(State.Toss);
            _tosses++;
            if (_sides[_server] is HumanTennis h) { Forget(h); Call(_server, "UDRI!", Look.Yellow, 1.2f, 56); }
            _ball.gameObject.SetActive(true);
            _ballNow = TossAt(0f);
            _ball.position = _ballNow;
            _trail.Clear();
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.2f, 1.5f);
        }

        void Forget(HumanTennis h)
        {
            _swingCursor[h.index] = _throwCursor[h.index] = h.body.Motion.Now;
            _pending[h.index] = false;
        }

        void Toss()
        {
            float t = Since;
            _ballNow = TossAt(t);
            if (_sides[_server] is not HumanTennis h)
            {
                if (t < 0.74f) return;
                _ballNow.y = 2.65f;
                BrainServe();
                return;
            }
            if (t > 0.45f && Swing(h, out var move))
            {
                float timing = t - (Time.time - move.time) - h.delay - TossIdeal;
                Serve(h, move, timing);
                return;
            }
            if (t < 0.45f) Forget(h);
            if (t < 1.75f) return;
            if (_tosses >= 3) { Fault("no swing"); return; }
            // The ball comes down untouched: it may be tossed again.
            Go(State.Serve);
            _handUpFor = -0.4f;
            Call(_server, "Nisi udario. Digni ruku još jednom.", Look.Yellow, 60f, 44);
            HideBall();
        }

        /// <summary>The next swing or throw of a player: a strong one with the other hand twice moves the racket there.</summary>
        bool Swing(HumanTennis h, out Move move)
        {
            var motion = h.body.Motion;
            if (!motion.Next(MoveKind.Swing, ref _swingCursor[h.index], out move) && !motion.Next(MoveKind.Throw, ref _throwCursor[h.index], out move)) return false;
            if (h.Swung(move.side)) ShowRacket(h.index, true);
            return true;
        }

        float Window => Prefs.Difficulty == 0 ? 0.3f : Prefs.Difficulty == 1 ? 0.25f : 0.2f;

        void Serve(HumanTennis h, Move move, float timing)
        {
            Learn(h, timing);
            float q = Mathf.Abs(timing) / (Window * 1.1f), power = Mathf.InverseLerp(2f, 8f, move.speed);
            Vector3 from = h.World(h.at + new Vector3(h.racketHand == 1 ? 0.22f : -0.22f, 2.65f, 0.45f));
            // Early goes wide, late to the middle; the way of the swing adds to it.
            float wide = Mathf.Clamp(0.5f - timing * 3f - move.direction.x * ServeSide * 0.35f, 0.06f, 0.94f);
            Vector3 land = new Vector3(-ServeSide * Mathf.Lerp(0.25f, TennisAthlete.HalfWidth - 0.3f, wide), 0f, TennisAthlete.NetZ + Mathf.Lerp(4.4f, 5.9f, power));
            var fate = Fate.In;
            if (q > 1f)
            {
                fate = timing > 0f ? Fate.Net : Fate.Out;
                land.z = TennisAthlete.NetZ + TennisAthlete.ServiceZ + 0.9f;
            }
            Launch(h.index, from, h.World(land), Mathf.Lerp(1f, 0.62f, power) * (1f + q * 0.12f) * (Versus ? 1.12f : 1f), fate, true, 0.72f);
            Struck(h, from, power);
            FileLog.Write($"[Tennis] P{h.index + 1} serve: {move.kind} {move.speed:0.0} m/s, timing {timing:+0.00;-0.00} s, {fate}, {Kmh(_flight)} km/h, delay {h.delay:0.00}");
        }

        void BrainServe()
        {
            float skill = _brain.skill;
            bool fault = Random.value < Mathf.Lerp(0.22f, 0.26f, skill) * (_serveTry == 0 ? 1f : 0.25f);
            float corner = Random.value < Mathf.Lerp(0.2f, 0.8f, skill) ? (Random.value < 0.5f ? 0.08f : 0.92f) : Random.Range(0.3f, 0.7f);
            Vector3 land = new Vector3(-ServeSide * Mathf.Lerp(0.3f, TennisAthlete.HalfWidth - 0.3f, corner), 0f, TennisAthlete.NetZ + Random.Range(4.4f, 6f));
            var fate = Fate.In;
            if (fault) { fate = Random.value < 0.5f ? Fate.Net : Fate.Out; land.z = TennisAthlete.NetZ + TennisAthlete.ServiceZ + Random.Range(0.3f, 1f); }
            float time = Mathf.Lerp(1.2f, 0.68f, skill) * Random.Range(0.94f, 1.08f) * (_serveTry == 0 ? 1f : 1.2f);
            Launch(1, _ballNow, _brain.World(land), time, fate, true, 0.7f);
            _brain.Hit(_brain.Local(_ballNow));
            Struck(_brain, _ballNow, 1f - time);
        }

        /// <summary>The ball leaves a racket: from here on everything about its flight is known.</summary>
        void Launch(int hitter, Vector3 from, Vector3 land, float time, Fate fate, bool serve, float bounciness, float keep = 0.6f)
        {
            _hitter = hitter;
            _serving = serve;
            _fate = fate;
            _bounced = _netted = false;
            var flight = BallFlight.To(from, land, time, bounciness, keep, _clock);
            if (fate == Fate.Net)
            {
                // Low enough to end in the net.
                for (int i = 0; i < 12 && flight.NetHeight > 0.75f; i++)
                {
                    land.z = Mathf.MoveTowards(land.z, TennisAthlete.NetZ, 0.6f);
                    flight = BallFlight.To(from, land, time * 0.94f, bounciness, keep, _clock);
                }
            }
            else
                for (int i = 0; i < 24 && flight.NetHeight < BallFlight.Net + 0.14f; i++) flight = BallFlight.To(from, land, time += 0.05f, bounciness, keep, _clock);
            _flight = flight;
            _meet = flight.Meet();
            // A deep hard ball is taken early, on the rise, not from the back wall.
            while (_meet > flight.time + 0.14f && _sides[1 - hitter].Local(flight.At(_meet)).z < -2.4f) _meet -= 0.02f;
            _contact = flight.At(_meet);
            _ballNow = from;
            Go(State.Rally);
            var other = _sides[1 - hitter];
            if (other is HumanTennis h) { Forget(h); }
            else if (fate == Fate.In || Random.value < 0.6f) _brain.Watch(_brain.Local(_contact));
            if (!serve) { _rally++; _longest = Mathf.Max(_longest, _rally); }
            _sides[hitter].fastest = Mathf.Max(_sides[hitter].fastest, Kmh(flight));
        }

        static int Kmh(BallFlight flight) => Mathf.RoundToInt(flight.Speed * 3.6f);

        void Struck(TennisAthlete a, Vector3 at, float power)
        {
            _hitAt[a.index] = Time.time;
            _hitPoint[a.index] = at;
            if (a is HumanTennis) PoseRecorder.Action(_serving ? "serve" : "stroke");
            ArcadeSfx.Play(ArcadeSfx.Hit, Mathf.Lerp(0.55f, 1f, power), Mathf.Lerp(0.85f, 1.15f, power));
            Sparks.Drops(at, new Color(0.9f, 1f, 0.5f, 0.6f), 6, 1.6f, 0.012f);
            if (a.index == 0) Shake(0.02f + 0.04f * power);
        }

        void Rally(float dt)
        {
            float t = _clock - _flight.start;
            if (_netted) { Fall(dt); if (Since > _flight.NetTime + 0.7f) Ended(); return; }
            _ballNow = _flight.At(t);
            if (_fate == Fate.Net && t >= _flight.NetTime)
            {
                _netted = true;
                _fallSpeed = new Vector3(0f, 0.4f, _hitter == 0 ? -0.6f : 0.6f);
                _ballNow.z = TennisAthlete.NetZ + (_hitter == 0 ? -0.12f : 0.12f);
                ArcadeSfx.Play(ArcadeSfx.Thud, 0.4f, 1.6f);
                return;
            }
            if (!_bounced && t >= _flight.time)
            {
                _bounced = true;
                ArcadeSfx.Play(ArcadeSfx.Pop, 0.45f, 0.7f);
                Sparks.Drops(_flight.bounce + Vector3.up * 0.03f, new Color(0.8f, 0.85f, 0.9f, 0.5f), 8, 1.2f, 0.015f);
                if (_fate == Fate.Out) { Ended(); return; }
            }
            if (_fate != Fate.In) return;
            if (_sides[Receiver] is HumanTennis h) { if (HumanReturn(h, t)) return; }
            else if (BrainReturn(t)) return;
            if (t >= _flight.Second) Ended();
        }

        // ---------- Returns ----------

        bool HumanReturn(HumanTennis h, float t)
        {
            int p = h.index;
            Vector3 contact = h.Local(_contact);
            float hand = h.racketHand == 1 ? 1f : -1f;
            while (Swing(h, out var move))
            {
                float timing = t - (Time.time - move.time) - h.delay - _meet;
                // Long before the ball is a take-back or a practice swing.
                if (timing < -Window * 1.7f) continue;
                float side = contact.x >= h.at.x ? 1f : -1f;
                // Away from the ball's way through the body is still the take-back, unless the ball is already there.
                if (timing < -0.1f && move.direction.x * side > 0.5f && move.direction.z < 0.45f) continue;
                if (_pending[p] && Mathf.Abs(_pendingTiming[p]) < Mathf.Abs(timing)) continue;
                _pending[p] = true;
                _pendingTiming[p] = timing;
                _pendingMove[p] = move;
            }
            // The ball is hit when it is there: a swing seen early waits for it.
            if (!_pending[p] || t < _meet) return false;
            _pending[p] = false;
            Vector3 ball = h.Local(_ballNow);
            float far = Mathf.Abs(ball.x - h.at.x);
            if (far > 1.75f || ball.y > 2.9f)
            {
                Call(p, "PREDALEKO", Look.Coral, 0.7f, 46);
                FileLog.Write($"[Tennis] P{p + 1} swung but was {far:0.0} m from the ball");
                return false;
            }
            Stroke(h, _pendingMove[p], _pendingTiming[p], ball, far, hand);
            return true;
        }

        void Stroke(HumanTennis h, Move move, float timing, Vector3 ball, float far, float hand)
        {
            Learn(h, timing);
            float side = ball.x >= h.at.x ? 1f : -1f, q = Mathf.Abs(timing) / Window;
            // Forehand or backhand by where the swing starts (research 23.12.): on the racket hand's side of the
            // body a forehand, across on the other side a backhand. Close to the middle the ball's side decides.
            float start = (move.from.x - h.body.Hips.x) * hand;
            bool backhand = start < -BackhandStart || (start <= BackhandStart && side != hand);
            float power = Mathf.InverseLerp(1.8f, 7.5f, move.speed) * Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(1.1f, 1.7f, far));
            bool lob = move.direction.y > 0.72f, smash = ball.y > 1.75f && move.direction.y < -0.2f, slice = !smash && move.direction.y < -0.42f;
            // Early pulls the ball across the body, late sends it down the line; the way of the swing adds to it.
            float aim = Mathf.Clamp(side * Mathf.Clamp(timing / 0.16f, -1f, 1f) * 0.75f + Mathf.Clamp(move.direction.x + side * 0.55f, -1f, 1f) * 0.5f - side * 0.1f, -1f, 1f);
            Vector3 land = new Vector3(aim * 3.6f, 0f, TennisAthlete.Length - Mathf.Lerp(4.2f, 1.4f, power));
            float time = Mathf.Lerp(1.6f, 0.95f, power) * (1f + 0.15f * q) * (Versus ? 1.12f : 1f), bounce = 0.74f, keep = 0.6f;
            string call = "";
            if (lob) { time = 2.2f; land.z = TennisAthlete.Length - 1.8f; bounce = 0.6f; call = "LOB"; }
            else if (smash) { time = 0.72f; call = "SMEČ!"; }
            else if (slice) { time *= 1.2f; bounce = 0.5f; keep = 0.55f; call = "SLAJS"; }
            else if (q < 0.3f) { time *= 0.9f; call = backhand ? "BEKEND, SAVRŠENO!" : "SAVRŠENO!"; }
            else call = timing < 0f ? "dijagonala" : "uz liniju";
            var fate = Fate.In;
            if (q > 1f)
            {
                // Far too early flies wide, far too late goes into the net.
                fate = timing < 0f ? Fate.Out : Fate.Net;
                land.x = -side * (TennisAthlete.HalfWidth + 0.35f + 0.8f * (q - 1f));
                call = timing < 0f ? "PRERANO" : "PREKASNO";
            }
            else if (q > 0.75f && power > 0.85f) { fate = Fate.Out; land.z = TennisAthlete.Length + 0.6f; call = "PREJAKO"; }
            h.returns++;
            _earned = true;
            Launch(h.index, _ballNow, h.World(land), time, fate, false, bounce, keep);
            Struck(h, _ballNow, power);
            Call(h.index, call, fate != Fate.In ? Look.Coral : q < 0.3f ? Look.Yellow : Color.white, 0.8f, q < 0.3f ? 60 : 44);
            if (fate == Fate.In) { AddPoints(h.index, ShotPoints(lob, smash, slice) + (q < 0.3f ? 5 : 0)); AddCombo(h.index); }
            FileLog.Write($"[Tennis] P{h.index + 1} {(backhand ? "backhand" : "forehand")} {call}: {move.speed:0.0} m/s dir ({move.direction.x:0.0},{move.direction.y:0.0},{move.direction.z:0.0}), timing {timing:+0.00;-0.00}, {far:0.0} m, aim {aim:0.0}, {fate}, {Kmh(_flight)} km/h, delay {h.delay:0.00}");
        }

        /// <summary>A swing starting this far (m) to one side of the hips is a forehand or a backhand whatever the ball does.</summary>
        const float BackhandStart = 0.08f;
        /// <summary>Points per shot in play (research 23.12.); a point won is 50, an ace 80.</summary>
        const int GroundPoints = 10, SlicePoints = 12, LobPoints = 15, SmashPoints = 25;

        static int ShotPoints(bool lob, bool smash, bool slice) => smash ? SmashPoints : lob ? LobPoints : slice ? SlicePoints : GroundPoints;

        /// <summary>The camera and the tracking are late by a fixed time: the player's own hits show how much.</summary>
        void Learn(HumanTennis h, float timing)
        {
            if (Mathf.Abs(timing) < Window * 1.4f) h.delay = Mathf.Clamp(h.delay + timing * 0.12f, 0.02f, 0.35f);
        }

        bool BrainReturn(float t)
        {
            if (t < _meet || t > _flight.Second - 0.04f) return false;
            Vector3 ball = _brain.Local(_ballNow);
            float shortBy = _brain.Short(ball), skill = _brain.skill;
            if (shortBy > 0.2f) return false;
            float stretch = Mathf.InverseLerp(0.8f, 1.45f, Mathf.Abs(ball.x - _brain.at.x)), hard = Mathf.InverseLerp(20f, 34f, _flight.Speed);
            float risk = Mathf.Lerp(0.15f, 0.025f, skill) + stretch * Mathf.Lerp(0.35f, 0.12f, skill) + hard * Mathf.Lerp(0.25f, 0.08f, skill) + _rally * 0.004f;
            bool error = Random.value < risk;
            var other = _sides[0];
            // Where the player is not: the better, the closer to the line.
            float away = -other.at.x > 0.3f ? -1f : -other.at.x < -0.3f ? 1f : Random.value < 0.5f ? -1f : 1f;
            bool attack = Random.value < Mathf.Lerp(0.22f, 0.82f, skill) && stretch < 0.8f;
            float x = attack ? away * Mathf.Lerp(2f, 3.6f, skill) : Random.Range(-1.9f, 1.9f);
            float time = Mathf.Lerp(1.75f, 1.08f, skill) * Random.Range(0.93f, 1.1f) * (attack ? 1f : 1.1f) * (1f + stretch * 0.2f), bounce = 0.74f;
            float deep = Random.Range(1.6f, Mathf.Lerp(5.5f, 3f, skill));
            string what = attack ? "attack" : "rally";
            if (attack && skill > 0.45f && Random.value < 0.12f) { deep = 9.2f; time = 1.5f; bounce = 0.5f; what = "drop shot"; }
            else if (stretch > 0.7f && Random.value < 0.5f) { time = 2.2f; bounce = 0.6f; deep = 2.2f; what = "lob"; }
            Vector3 land = new Vector3(x, 0f, TennisAthlete.Length - deep);
            var fate = Fate.In;
            if (error)
            {
                fate = Random.value < 0.45f ? Fate.Net : Fate.Out;
                if (Random.value < 0.5f) land.x = Mathf.Sign(x) * (TennisAthlete.HalfWidth + Random.Range(0.2f, 0.7f));
                else land.z = TennisAthlete.Length + Random.Range(0.3f, 1f);
            }
            _brain.returns++;
            Launch(1, _ballNow, _brain.World(land), time, fate, false, bounce);
            _brain.Hit(ball);
            Struck(_brain, _ballNow, 1.4f - time);
            FileLog.Write($"[Tennis] {_brain.name} {what} to x {land.x:0.0}: stretch {stretch:0.0}, risk {risk:0.00}, {fate}, {Kmh(_flight)} km/h");
            return true;
        }

        // ---------- Points, games, the set ----------

        /// <summary>The ball is dead: in the net, out, or bounced twice.</summary>
        void Ended()
        {
            if (_serving && _fate != Fate.In) { Fault(_fate == Fate.Net ? "net" : "out"); return; }
            var hitter = _sides[_hitter];
            if (_fate == Fate.In)
            {
                if (_serving) { hitter.aces++; Win(_hitter, "AS!"); }
                else { hitter.winners++; Win(_hitter, "POEN!"); }
                return;
            }
            hitter.errors++;
            Win(1 - _hitter, _fate == Fate.Net ? "MREŽA" : "AUT");
        }

        void Fault(string why)
        {
            _sides[_server].faults++;
            FileLog.Write($"[Tennis] Fault by P{_server + 1}: {why}");
            if (_serveTry == 0)
            {
                _serveTry = 1;
                ShowBanner(why == "net" ? "MREŽA" : why == "out" ? "AUT" : "POGREŠKA", Look.Orange, 0.9f);
                StartServe();
                return;
            }
            Win(1 - _server, "DVOSTRUKA POGREŠKA");
        }

        static readonly string[] Names = { "0", "15", "30", "40" };

        string PointsText(int p)
        {
            int a = _sides[p].points, b = _sides[1 - p].points;
            return a >= 3 && b >= 3 ? (a > b ? "PR" : "40") : Names[Mathf.Min(a, 3)];
        }

        void Win(int p, string why)
        {
            var a = _sides[p];
            var b = _sides[1 - p];
            a.points++;
            bool human = a is HumanTennis;
            // The longest rally that ended in a point is the one to see again.
            Replay.Mark((a.at + b.at) * 0.5f, why == "AS!" ? "AS" : $"POEN · izmjena {_rally}", why == "AS!" ? 2f : 1f + _rally * 0.3f);
            // Points given away by the other side are not the player's merit.
            if (human && _earned) AddPoints(p, why == "AS!" ? 80 : 50);
            else if (human && why == "AS!") AddPoints(p, 80);
            if (_sides[1 - p] is HumanTennis) BreakCombo(1 - p);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 0.35f + 0.05f * Mathf.Min(_rally, 9));
            if (Versus) { Call(p, why == "AS!" ? "AS!" : "POEN!", Look.Yellow, 1.5f, 72); Call(1 - p, why is "AS!" or "POEN!" ? "" : why, Look.Coral, 1.5f, 56); }
            string score;
            bool game = a.points >= 4 && a.points - b.points >= 2, match = false;
            if (game)
            {
                a.games++;
                a.points = b.points = 0;
                match = a.games >= _gamesToWin;
                _server = 1 - _server;
                score = $"GEM: {a.name}\n<size=56>{_sides[0].games} : {_sides[1].games}</size>";
                ArcadeSfx.Play(ArcadeSfx.Sting, 0.7f);
            }
            else if (a.points >= 3 && b.points >= 3) score = $"{why}\n<size=56>{(a.points == b.points ? "IZJEDNAČENO" : $"PREDNOST: {a.name}")}</size>";
            else score = $"{why}\n<size=56>{PointsText(0)} : {PointsText(1)}</size>";
            FileLog.Write($"[Tennis] {why} to P{p + 1} after {_rally} shots: {PointsText(0)}:{PointsText(1)}, games {_sides[0].games}:{_sides[1].games}");
            Refresh();
            if (match) { Finish(p); return; }
            ShowBanner(score, human || Versus ? Look.Green : Look.Orange, 1.7f);
            Go(State.Point);
        }

        void Finish(int winner)
        {
            _winner = winner;
            Go(State.Over);
            ShowBanner($"GEM, SET, MEČ\n<size=60>{_sides[winner].name}  {_sides[winner].games} : {_sides[1 - winner].games}</size>", winner == 0 || Versus ? Look.Yellow : Look.Coral, FinaleSeconds);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 1f);
            if (!Versus)
            {
                _brain.Celebrate(winner == 1);
                _rivalNote = Rivals.Book("Tenis", winner == 0, true);
                if (winner == 0) AddPoints(0, 300);
            }
            FileLog.Write($"[Tennis] Match to P{winner + 1}: {Stats(0)} | {Stats(1)}");
        }

        protected override void OnRoundEnd()
        {
            ArcadeSfx.Crowd(0.06f);
            HideBall();
            for (int p = 0; p < 2; p++) _calls[p].text = "";
        }

        void Refresh()
        {
            string Row(int p) => $"{(p == _server ? "●" : "   ")} {_sides[p].name,-14}";
            _scoreText.text = $"{Row(0)}  <color=#FFC63D>{_sides[0].games}</color>   {PointsText(0)}\n{Row(1)}  <color=#FFC63D>{_sides[1].games}</color>   {PointsText(1)}";
            for (int p = 0; p < 2; p++)
            {
                _rowNames[p].text = _sides[p].name;
                _rowGames[p].text = _sides[p].games.ToString();
                _rowPoints[p].text = PointsText(p);
                _serveDots[p].enabled = p == _server;
            }
            // The faces are drawn once the players stand on court.
            if (!_facesTaken && Current == Phase.Play)
            {
                _facesTaken = true;
                for (int p = 0; p < 2; p++)
                {
                    _faceTextures[p] = Portrait.Take(p == 1 && !Versus ? _rival : _people[p], _faceTextures[p]);
                    _faces[p].texture = _faceTextures[p];
                    _faces[p].color = _faceTextures[p] != null ? Color.white : new Color(1f, 1f, 1f, 0f);
                }
            }
        }

        void Call(int p, string text, Color color, float seconds, int size = 60)
        {
            if (_sides[p] is not HumanTennis) return;
            _calls[p].text = text;
            _calls[p].color = color;
            _calls[p].fontSize = size;
            _callUntil[p] = Time.time + seconds;
        }

        // ---------- What is seen ----------

        void HideBall()
        {
            _ball.gameObject.SetActive(false);
            _shadow.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
        }

        void Fall(float dt)
        {
            // A dead ball drops and rolls out.
            _fallSpeed.y -= 9.81f * dt;
            _ballNow += _fallSpeed * dt;
            if (_ballNow.y < BallSize * 0.5f + 0.02f) { _ballNow.y = BallSize * 0.5f + 0.02f; _fallSpeed = new Vector3(_fallSpeed.x, Mathf.Abs(_fallSpeed.y) * 0.45f, _fallSpeed.z) * 0.9f; }
        }

        void Show(float dt)
        {
            for (int p = 0; p < 2; p++)
            {
                var person = p == 1 && !Versus ? _rival : _people[p];
                if (person == null) continue;
                if (_sides[p] is TennisBrain brain)
                {
                    person.pose = brain.puppet.joints;
                    person.yaw = 180f;
                    continue;
                }
                var h = (HumanTennis)_sides[p];
                Vector3 hips = new Vector3(h.body.Visible ? h.body.Hips.x : h.home, 0f, 0f);
                person.source = h.body;
                person.pose = null;
                // A full turn looks the same as none and keeps the arm's help on.
                person.yaw = p == 0 ? 360f : 180f;
                person.turnPivot = hips;
                person.offset = h.World(h.at) - hips;
                person.stride = h.velocity;
                // At the hit the racket meets the ball, whatever the tracking still shows.
                float since = Time.time - _hitAt[p], amount = Mathf.Clamp01(1f - since / 0.2f);
                Vector3 toBall = _hitPoint[p] - (h.World(h.at) + Vector3.up * 1.35f);
                person.strike = (h.racketHand, _hitPoint[p] - toBall.normalized * 0.42f, amount);
            }
            if (Current != Phase.Play || !_ball.gameObject.activeSelf)
            {
                if (Current != Phase.Play) HideBall();
                return;
            }
            _ball.position = _ballNow;
            _ball.Rotate(720f * dt, 0f, 0f);
            _shadow.gameObject.SetActive(true);
            _shadow.position = new Vector3(_ballNow.x, 0.045f, _ballNow.z);
            _shadow.localScale = Vector3.one * Mathf.Lerp(0.34f, 0.2f, _ballNow.y / 3f);
            // Where it will bounce, for the one who has to run.
            bool landing = _state == State.Rally && !_bounced && _fate != Fate.Net && _sides[Receiver] is HumanTennis;
            _marker.gameObject.SetActive(landing);
            if (!landing) return;
            float left = 1f - Mathf.Clamp01((_clock - _flight.start) / _flight.time);
            _marker.position = new Vector3(_flight.bounce.x, 0.05f, _flight.bounce.z);
            _marker.localScale = Vector3.one * Mathf.Lerp(0.3f, 0.85f, left);
        }

        void Cameras(float dt)
        {
            (Vector3 eye, Vector3 look) Behind(int p)
            {
                var a = _sides[p];
                float back = Versus ? 8.2f : 7.8f;
                Vector3 eye = new Vector3(a.at.x * 0.72f, Versus ? 3f : 3.4f, Mathf.Clamp(a.at.z, -2.5f, 6f) - back);
                return (a.World(eye), a.World(new Vector3(a.at.x * 0.4f, 0.85f, 8f)));
            }
            var (eye, look) = Behind(0);
            if ((Current == Phase.Ready || CountingDown) && !Versus)
            {
                // The entrance: past the rival, then back behind the player.
                float back = CountingDown ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.7f, 0.3f, CountdownLeft)) : 0f;
                Vector3 rival = _brain.World(_brain.at);
                eye = Vector3.Lerp(rival + new Vector3(1.6f + Mathf.Sin(Time.time * 0.3f) * 0.4f, 1.5f, -2.6f), eye, back);
                look = Vector3.Lerp(rival + new Vector3(-0.3f, 1.25f, 0f), look, back);
            }
            else if (_state == State.Over && _winner == 1 && !Versus)
            {
                Vector3 rival = _brain.World(_brain.at);
                float k = Mathf.SmoothStep(0f, 1f, (Since - 0.6f) / 2f);
                eye = Vector3.Lerp(eye, rival + new Vector3(1.2f, 1.6f, -3f), k);
                look = Vector3.Lerp(look, rival + new Vector3(0f, 1.3f, 0f), k);
            }
            if (_view == Vector3.zero) { _view = eye; _viewAt = look; }
            float f = 1f - Mathf.Exp(-dt / 0.13f);
            _view = Vector3.Lerp(_view, eye, f);
            _viewAt = Vector3.Lerp(_viewAt, look, f);
            PlaceCamera(_view, _viewAt);
            if (!Versus) return;
            var (eye2, look2) = Behind(1);
            var t = _second.transform;
            t.position = Vector3.Lerp(t.position, eye2, (t.position - eye2).sqrMagnitude > 30f ? 1f : f);
            t.rotation = Quaternion.LookRotation(look2 - t.position);
        }

        // ---------- Results ----------

        protected override int Winner() => _winner >= 0 ? _winner
            : _sides[0].games != _sides[1].games ? (_sides[0].games > _sides[1].games ? 0 : 1)
            : _sides[0].points == _sides[1].points ? -1 : _sides[0].points > _sides[1].points ? 0 : 1;

        string Stats(int p)
        {
            var a = _sides[p];
            return $"{a.name}: vineri {a.winners}, asevi {a.aces}, pogreške {a.errors + a.faults}, najbrža {a.fastest} km/h";
        }

        protected override string ResultText(bool record, int best)
        {
            int winner = Winner();
            return $"{(winner == 0 ? "POBJEDA" : winner == 1 ? "PORAZ" : "NERIJEŠENO")}|Gemovi {_sides[0].games} : {_sides[1].games}  ·  {_rivalNote}\n{Stats(0)}";
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return $"{(winner < 0 ? "NERIJEŠENO" : $"{_sides[winner].name} POBJEĐUJE")}|Gemovi {_sides[0].games} : {_sides[1].games}  ·  najduža izmjena {_longest}\n{Stats(0)}\n{Stats(1)}";
        }

        // ---------- The simulated players for the editor test ----------

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => 0f;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length && p < 2; p++)
                if (_sides[p] is HumanTennis h && h.body != null) Bot(simulators[p], h, simulators.Length < 2 ? 0f : p == 0 ? -0.8f : 0.8f);
        }

        void Bot(PoseSimulator simulator, HumanTennis h, float middle)
        {
            float x = middle, hip = h.body.Hips.x;
            Vector3 left = new Vector3(hip - 0.18f, 1.1f, 0.3f), right = new Vector3(hip + 0.25f, 1.1f, 0.3f);
            // A little early or late each time, so the shots go to different places.
            float early = Mathf.Sin((_rally + _clock * 0.1f) * 2.3f) * 0.1f, lead = h.delay - 0.16f + early;
            if (_state == State.Serve && _server == h.index && Since > 1.1f) right = new Vector3(hip + 0.16f, 2.2f, 0.05f);
            else if (_state == State.Toss && _server == h.index)
                right = Since < TossIdeal + lead ? new Vector3(hip + 0.16f, 2.15f, 0f) : new Vector3(hip - 0.05f, 1.2f, 0.5f);
            else if (_state == State.Rally && Receiver == h.index)
            {
                float t = _clock - _flight.start;
                Vector3 ball = h.Local(_contact);
                float side = ball.x > h.at.x ? 1f : -1f;
                x = Mathf.Clamp(h.home + (ball.x - side * 0.65f - h.startX) / h.gain, middle - 0.7f, middle + 0.7f);
                if (t > _meet - 0.75f) right = t < _meet + lead ? new Vector3(hip + side * 0.5f, 1.1f, 0.12f) : new Vector3(hip - side * 0.25f, 1.35f, 0.5f);
            }
            BotDriver.Exact(simulator, left, right, x, 0f, 1.6f);
        }

        public bool TestPassed(out string summary)
        {
            summary = $"{Stats(0)}, returns {_sides[0].returns} | {Stats(1)}, returns {_sides[1].returns} | games {_sides[0].games}:{_sides[1].games}, points {PointsText(0)}:{PointsText(1)}, longest rally {_longest}{(Versus ? "" : $", skill {_brain.skill:0.00}")}";
            return _sides[0].returns >= 5 && _sides[1].returns >= 5 && _longest >= 4;
        }
    }
}
