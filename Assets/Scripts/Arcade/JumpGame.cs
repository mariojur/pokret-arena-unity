using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Skok u dalj: three attempts. The player runs on the spot to speed up down the run-up, then jumps for real
    /// before the white take-off board. The faster the run, the higher the jump and the closer to the board,
    /// the longer the jump into the sand. Running over the board without jumping is a foul.
    /// </summary>
    public sealed class JumpGame : ArcadeGame, IBotGame, IBotLegs
    {
        const float Board = 20f, Lane = 1.6f, EarliestTakeOff = 13f, FoulLine = 0.3f, JumpRise = 0.07f;
        const int Attempts = 3;
        const string RecordKey = "jump.metres";

        enum Stage_ { RunUp, Flight, Landed }

        protected override string Title => "SKOK U DALJ";
        // Players throw their arms up when they jump and when they land: no pause then.
        protected override bool HandsUpIsAMove => true;
        protected override bool HandsUpWanted => _stage != Stage_.RunUp || _position > EarliestTakeOff;
        protected override string HowTo =>
            "Trči na mjestu da se zaletiš, a prije bijele daske\nSKOČI uvis! Brži zalet i skok bliže dasci = dalji skok.\nImaš tri pokušaja.";
        protected override Color Accent => Look.Yellow;
        protected override float RoundSeconds => 90f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Track);
        protected override Color[] HandColors => new[] { Look.Orange, Look.Orange };

        readonly RunMeter _meter = new RunMeter();
        Stage_ _stage;
        Transform _world, _mark;
        float _position, _speed, _flight, _flightTime, _takeOff, _riseMax, _jump, _wait;
        int _attempt;
        float[] _results = new float[Attempts];
        float _best;
        Text _attemptText, _bestText, _toBoard;
        bool _prompted;

        public int Jumps { get; private set; }
        public int Fouls { get; private set; }
        public float Best => _best;

        protected override void Build()
        {
            Avatar.shirtColor = Look.Yellow;
            _world = Stage.transform;
            var pit = new GameObject("Jump Pit").transform;
            pit.SetParent(_world, false);
            pit.localPosition = new Vector3(-Lane * 0.5f, 0f, 0f);
            var white = Outdoor.Paint(Color.white, 0.3f);
            // The take-off board, with a band of plasticine past it that shows a foul.
            Outdoor.Solid("Board", Neon.Cube, white, pit, new Vector3(0f, 0.01f, Board - 0.1f), new Vector3(1.5f, 0.02f, 0.2f), null, false);
            Outdoor.Solid("Foul Band", Neon.Cube, Outdoor.Paint(new Color(0.85f, 0.3f, 0.3f), 0.3f), pit, new Vector3(0f, 0.012f, Board + 0.05f), new Vector3(1.5f, 0.02f, 0.1f), null, false);
            // The sand pit: a long tray of warm sand with a wooden edge, starting a metre past the board.
            var sand = Props.Ground("coast_sand_01", new Vector2(3f, 11f), 2.5f, new Color(1.08f, 1.02f, 0.92f)) ?? Outdoor.Paint(new Color(0.93f, 0.8f, 0.56f), 0.05f);
            Outdoor.Solid("Sand", Neon.Cube, sand, pit, new Vector3(0f, 0.02f, Board + 1f + 5.5f), new Vector3(3f, 0.04f, 11f), null, false);
            var wood = Outdoor.Paint(new Color(0.6f, 0.42f, 0.25f), 0.3f);
            foreach (float x in new[] { -1.55f, 1.55f })
                Outdoor.Solid("Edge", Neon.Cube, wood, pit, new Vector3(x, 0.05f, Board + 6.5f), new Vector3(0.1f, 0.1f, 11.1f), null, false);
            // Distance marks beside the pit, every metre, with numbers from 3 to 9.
            for (int m = 3; m <= 9; m++)
            {
                float z = Board + m;
                Outdoor.Solid("Mark", Neon.Cube, white, pit, new Vector3(-1.8f, 0.05f, z), new Vector3(0.5f, 0.02f, 0.05f), null, false);
                var sign = Outdoor.Solid("Sign", Neon.Cube, Outdoor.Paint(Look.Teal, 0.4f), pit, new Vector3(-2.15f, 0.35f, z), new Vector3(0.05f, 0.5f, 0.5f), null, false);
                var label = new GameObject("Number").AddComponent<TextMesh>();
                label.transform.SetParent(pit, false);
                label.transform.localPosition = new Vector3(-2.1f, 0.36f, z);
                label.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                label.text = m.ToString();
                label.font = Look.Heavy;
                label.GetComponent<MeshRenderer>().sharedMaterial = Look.Heavy.material;
                label.fontSize = 64;
                label.characterSize = 0.06f;
                label.anchor = TextAnchor.MiddleCenter;
                label.color = Color.white;
            }
            // Where the player lands: a dent in the sand with a flag.
            _mark = new GameObject("Landing").transform;
            _mark.SetParent(pit, false);
            Outdoor.Solid("Dent", Neon.Cylinder, Outdoor.Paint(new Color(0.8f, 0.66f, 0.42f), 0.05f), _mark, new Vector3(0f, 0.04f, 0f), new Vector3(0.5f, 0.005f, 0.3f), null, false);
            Outdoor.Solid("Flag Pole", Neon.Cylinder, white, _mark, new Vector3(-1.4f, 0.4f, 0f), new Vector3(0.03f, 0.4f, 0.03f), null, false);
            Outdoor.Solid("Flag", Neon.Cube, Outdoor.Paint(Look.Orange, 0.3f), _mark, new Vector3(-1.25f, 0.7f, 0f), new Vector3(0.28f, 0.18f, 0.02f), null, false);
            _mark.gameObject.SetActive(false);

            var attempt = Look.HudPill(ScreenRoot, "Attempt", 26f);
            UiKit.Place(attempt.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(420f, 60f));
            _attemptText = Look.Text(attempt.transform, "", 32, Color.white);
            UiKit.Fill(_attemptText.rectTransform);
            var best = Look.HudPill(ScreenRoot, "Best", 26f);
            UiKit.Place(best.rectTransform, new Vector2(0f, 0f), new Vector2(200f, 60f), new Vector2(320f, 60f));
            _bestText = Look.Text(best.transform, "", 28, Color.white);
            UiKit.Fill(_bestText.rectTransform);
            _toBoard = Look.Text(ScreenRoot, "", 40, Look.Yellow);
            var outline = _toBoard.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.05f, 0.22f, 0.18f, 0.9f);
            outline.effectDistance = new Vector2(3f, -3f);
            UiKit.Place(_toBoard.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(800f, 60f));
            PlaceCamera(new Vector3(-1.2f, 2f, -4.4f), new Vector3(0.4f, 1.1f, 6f));
        }

        protected override void OnRoundStart()
        {
            _attempt = 0;
            _best = 0f;
            Jumps = Fouls = 0;
            for (int i = 0; i < Attempts; i++) _results[i] = -1f;
            NewAttempt();
        }

        void NewAttempt()
        {
            _stage = Stage_.RunUp;
            _position = 0f;
            _speed = 0f;
            _prompted = false;
            _meter.Reset();
            Avatar.offset = Vector3.zero;
            _mark.gameObject.SetActive(false);
            Place();
            Labels();
        }

        protected override void OnPlay(float dt)
        {
            switch (_stage)
            {
                case Stage_.RunUp: RunUp(dt); break;
                case Stage_.Flight: Fly(dt); break;
                default:
                    _wait -= dt;
                    if (_wait <= 0f)
                    {
                        _attempt++;
                        if (_attempt >= Attempts) FinishRound();
                        else NewAttempt();
                    }
                    break;
            }
            Place();
        }

        void RunUp(float dt)
        {
            _meter.Update(Body, dt);
            _speed = _meter.Speed;
            _position += _speed * dt;
            float left = Board - _position;
            if (!_prompted && left < 4f)
            {
                _prompted = true;
                ShowBanner("SKOČI!", Look.Orange, 1f);
                ArcadeSfx.Play(ArcadeSfx.Go, 0.6f);
            }
            _toBoard.text = left > 0f ? $"do daske {left:0.0} m" : "";
            // A jump: the hips rise clearly above standing height.
            if (_position > EarliestTakeOff && Body.Visible && Body.Rise > JumpRise)
            {
                TakeOff();
                return;
            }
            if (_position > Board + FoulLine)
            {
                Fouls++;
                _results[_attempt] = 0f;
                Popup("PRESTUP!", new Vector3(0f, 2f, 2f), Look.Coral, 90, 1.4f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.7f);
                _stage = Stage_.Landed;
                _wait = 2f;
                _toBoard.text = "";
                Labels();
            }
        }

        void TakeOff()
        {
            Pose.PoseRecorder.Action("jump");
                        _stage = Stage_.Flight;
            _takeOff = _position;
            _riseMax = Body.Rise;
            _flight = 0f;
            // How far, worked out now from the run-up speed; the height of the jump adds to it while rising.
            _jump = JumpLength(_speed, _riseMax);
            _flightTime = 0.55f + _jump * 0.06f;
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.8f);
            _toBoard.text = "";
        }

        float JumpLength(float speed, float rise)
        {
            float spring = 0.85f + 0.3f * Mathf.Clamp01((rise - JumpRise) / 0.2f + 0.3f);
            float fromTakeOff = speed * 0.78f * spring;
            // Measured from the board: jumping early loses what is left before it.
            return Mathf.Max(0.5f, fromTakeOff - Mathf.Max(0f, Board - _takeOff));
        }

        void Fly(float dt)
        {
            _flight += dt;
            if (_flight < 0.3f && Body.Visible)
            {
                _riseMax = Mathf.Max(_riseMax, Body.Rise);
                _jump = JumpLength(_speed, _riseMax);
            }
            float k = Mathf.Clamp01(_flight / _flightTime);
            _position = Mathf.Lerp(_takeOff, Board + _jump, k);
            Avatar.offset = new Vector3(0f, 4f * k * (1f - k) * (0.5f + _jump * 0.06f), 0f);
            if (k < 1f) return;
            // Landed in the sand.
            Avatar.offset = Vector3.zero;
            Jumps++;
            _results[_attempt] = _jump;
            bool best = _jump > _best;
            _best = Mathf.Max(_best, _jump);
            int points = Mathf.RoundToInt(_jump * 100f);
            AddScore(points, new Vector3(0f, 2f, 1.5f), Look.Yellow, $"{_jump:0.00} m");
            if (best && _attempt > 0) ShowBanner("NAJBOLJI SKOK!", Look.Orange, 1.4f);
            Sparks.Burst(new Vector3(0f, 0.15f, 0.2f), new Color(0.93f, 0.8f, 0.55f), 50, 2.2f, 0.07f);
            ArcadeSfx.Play(ArcadeSfx.Thud, 0.9f);
            _mark.localPosition = new Vector3(0f, 0f, Board + _jump);
            _mark.gameObject.SetActive(true);
            float record = PlayerPrefs.GetFloat(RecordKey, 0f);
            if (_jump > record) PlayerPrefs.SetFloat(RecordKey, _jump);
            _stage = Stage_.Landed;
            _wait = 2.6f;
            Labels();
        }

        void Place()
        {
            _world.position = new Vector3(Lane * 0.5f, 0f, -_position);
        }

        void Labels()
        {
            _attemptText.text = $"SKOK {Mathf.Min(_attempt + 1, Attempts)} / {Attempts}";
            _bestText.text = _best > 0f ? $"NAJBOLJI {_best:0.00} m" : "NAJBOLJI –";
        }

        protected override string ResultText(bool record, int best)
        {
            float top = PlayerPrefs.GetFloat(RecordKey, 0f);
            return $"{_best:0.00} m|{(record ? "NOVI REKORD!" : $"Rekord: {top:0.00} m")}";
        }

        // ---------- The simulated player: runs, then jumps a couple of metres before the board ----------

        bool BotRunning => Current == Phase.Play && _stage == Stage_.RunUp && _position < Board - 1.4f;

        public Vector3? BotLeg(int side)
        {
            if (!BotRunning) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            return s < 0.2f ? (Vector3?)null : new Vector3(side == 0 ? 0.1f : -0.1f, -0.45f, -0.9f);
        }

        public Vector3? BotHand(int side)
        {
            if (Current != Phase.Play) return null;
            if (_stage != Stage_.RunUp || !BotRunning)
                return new Vector3(Body.Shoulders.x + (side == 0 ? -0.3f : 0.3f), Body.Shoulders.y + 0.35f, 0.3f);
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            return new Vector3(Body.Shoulders.x + (side == 0 ? -0.25f : 0.25f), Body.Shoulders.y - 0.3f - s * 0.15f, 0.3f);
        }

        public float? BotStep() => null;

        public float BotLift() => Current == Phase.Play && _stage == Stage_.RunUp && _position >= Board - 1.4f ? 0.35f : 0f;

        public bool TestPassed(out string summary)
        {
            summary = $"jumps {Jumps}, fouls {Fouls}, best {_best:0.00} m";
            return Jumps >= 2 && _best > 3f;
        }
    }
}
