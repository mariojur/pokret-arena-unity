using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Kuglanje: a match on four lanes beside each other, everybody bowling at the same time, with the real score sheet
    /// (strikes and spares count the next balls). A step to the side moves the bowler along the line, the arm swings from
    /// low behind to the front and the ball goes: how fast is the arm, where is the way it swung, and a hand that goes
    /// across at the end makes it curve. Alone against three rivals; two players on their own halves of the screen.
    /// </summary>
    public sealed class BowlingGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float ShotClock = 14f, Reset = 2.1f, Watch = 2.3f;

        protected override string Title => "KUGLANJE";
        protected override bool TwoPlayers => true;
        protected override bool Timed => false;
        protected override float RoundSeconds => 600f;
        protected override string HowTo =>
            "Turnir na četiri staze: tko sruši najviše čunjeva?\nKorakni lijevo ili desno za mjesto. Spusti ruku, pa zamahni odozdo prema naprijed.\nBrži zamah je jača kugla, a ruka u stranu na kraju zakrivi je.";
        protected override string RivalLine => $"{Rivals.Name("Kuglanje", false)} i još dvoje  ·  {Rivals.Line("Kuglanje")}";
        protected override Color Accent => Look.Orange;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Alley);

        enum Step { Aim, Approach, Roll, Pins, Clear, Done }

        /// <summary>One lane: its bowler (a player or the computer), ball, pins and score sheet.</summary>
        sealed class Lane
        {
            public int index, player = -1; // -1: the computer
            public float x;
            public string name;
            public BodySpace body;
            public PoseCharacter person;
            public BowlingSheet sheet;
            public PinDeck deck;
            public Transform ball, sweeper;
            public Transform[] pins;
            public Step step;
            public float since, wait, clock;
            // The throw.
            public float at, aim, speed, sideways, curve;
            public Vector3 ballAt;
            public bool gutter, scored;
            public int hand = 1, before;
            // The player's hands.
            public readonly float[] lowAt = { -9f, -9f }, peak = new float[2];
            public readonly Vector3[] low = new Vector3[2];
            public float home;
            public bool placed;
            public int frame;
            // The computer.
            public Puppet puppet;
            public float skill, mood, moodUntil;
            public Vector3 handAt = new Vector3(0.2f, 1f, 0.3f);
            // Score sheet.
            public Text nameText, total;
            public Text[] cells;
            public Image row;
            public int sum;
            public bool Human => player >= 0;
        }

        readonly Lane[] _lanes = new Lane[BowlingHall.Lanes];
        readonly PoseCharacter[] _rivals = new PoseCharacter[3];
        PoseCharacter[] _people;
        Camera _second;
        readonly Camera[] _insets = new Camera[2], _frames_ = new Camera[2];
        Image _divider;
        readonly Text[] _calls = new Text[2];
        readonly float[] _callUntil = new float[2];
        readonly Vector3[] _eye = new Vector3[2], _look = new Vector3[2];
        Transform[] _guides;
        int _frames = 5;
        float _overAt = -1f;
        string _rivalNote = "";
        Material _pinWhite, _pinRed;

        public bool Versus { get; private set; }
        Lane LaneOf(int player) => _lanes[player == 0 ? 1 : 2];

        protected override void Build()
        {
            _people = new[] { Avatar.character, Avatar2 != null ? Avatar2.character : null };
            Avatar.enabled = false;
            if (Avatar2 != null) Avatar2.enabled = false;
            for (int i = 0; i < 3; i++) _rivals[i] = TakeCharacter("Opponent " + (i + 1));
            _pinWhite = Outdoor.Paint(new Color(0.97f, 0.96f, 0.93f), 0.7f);
            _pinRed = Outdoor.Paint(new Color(0.85f, 0.16f, 0.15f), 0.7f);
            var colours = new[] { new Color(0.55f, 0.3f, 0.7f), PlayersView.Colors[0], PlayersView.Colors[1], new Color(0.3f, 0.62f, 0.35f) };
            for (int i = 0; i < _lanes.Length; i++)
            {
                var lane = _lanes[i] = new Lane { index = i, x = BowlingHall.LaneX(i), deck = new PinDeck(17 * i + System.Environment.TickCount), sheet = new BowlingSheet(5) };
                lane.ball = Neon.Shape("Ball", Neon.Sphere, Outdoor.Painted(Marble(colours[i], i), Color.white, 0.9f), transform).transform;
                lane.ball.localScale = Vector3.one * PinDeck.BallRadius * 2f;
                lane.ball.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                lane.pins = new Transform[10];
                for (int k = 0; k < 10; k++)
                {
                    var pin = Outdoor.Solid("Pin", BowlingHall.Pin, _pinWhite, transform, Vector3.zero, Vector3.one);
                    pin.GetComponent<MeshRenderer>().sharedMaterials = new[] { _pinWhite, _pinRed };
                    lane.pins[k] = pin.transform;
                }
                lane.sweeper = Outdoor.Solid("Sweeper", Neon.Cube, Outdoor.Paint(new Color(0.15f, 0.17f, 0.2f), 0.5f), transform, Vector3.zero, new Vector3(1.5f, 0.3f, 0.05f)).transform;
            }
            _guides = new Transform[2];
            for (int p = 0; p < 2; p++)
            {
                _guides[p] = Outdoor.Solid("Guide", Neon.Quad, Neon.Fade(new Color(1f, 1f, 1f, 0.45f), Texture2D.whiteTexture), transform, Vector3.zero, Vector3.one, Quaternion.Euler(90f, 0f, 0f), false).transform;
                _guides[p].gameObject.SetActive(false);
            }
            _second = new GameObject("Second Camera", typeof(Camera)).GetComponent<Camera>();
            _second.CopyFrom(Stage.View);
            var data = _second.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            _second.gameObject.SetActive(false);
            // A small picture of the pins, as on television: the bowler stays in the big one.
            for (int p = 0; p < 2; p++)
            {
                _frames_[p] = new GameObject("Pin Frame", typeof(Camera)).GetComponent<Camera>();
                _frames_[p].clearFlags = CameraClearFlags.SolidColor;
                _frames_[p].backgroundColor = Color.white;
                _frames_[p].cullingMask = 0;
                _frames_[p].depth = 5;
                _insets[p] = new GameObject("Pin Camera", typeof(Camera)).GetComponent<Camera>();
                _insets[p].CopyFrom(Stage.View);
                _insets[p].depth = 6;
                _insets[p].fieldOfView = 30f;
                _insets[p].GetUniversalAdditionalCameraData().renderPostProcessing = true;
                _frames_[p].gameObject.SetActive(false);
                _insets[p].gameObject.SetActive(false);
            }
            Sheet();
            Seat(false);
        }

        static Texture2D Marble(Color colour, int seed) => Scenery.Texture("Marble" + seed, 64, 64, (u, v) =>
        {
            float n = Mathf.PerlinNoise(u * 6f + seed * 9f + Mathf.PerlinNoise(v * 5f, seed) * 2f, v * 6f);
            return Color.Lerp(colour * 0.65f, Color.Lerp(colour, Color.white, 0.45f), Mathf.SmoothStep(0.25f, 0.75f, n));
        });

        // ---------- The score sheet ----------

        void Sheet()
        {
            var board = Look.HudPill(ScreenRoot, "Bowling Sheet", 22f);
            UiKit.Place(board.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -146f), new Vector2(620f, 196f));
            for (int i = 0; i < _lanes.Length; i++)
            {
                var lane = _lanes[i];
                float y = -10f - i * 44f;
                lane.row = Look.Image(board.transform, "Row", Look.Round, new Color(1f, 1f, 1f, 0f), true);
                UiKit.Place(lane.row.rectTransform, new Vector2(0f, 1f), new Vector2(10f, y), new Vector2(600f, 42f));
                lane.nameText = Look.Text(board.transform, "", 25, Color.white, TextAnchor.MiddleLeft);
                UiKit.Place(lane.nameText.rectTransform, new Vector2(0f, 1f), new Vector2(22f, y), new Vector2(210f, 42f));
                lane.cells = new Text[5];
                for (int f = 0; f < 5; f++)
                {
                    lane.cells[f] = Look.Text(board.transform, "", 25, new Color(0.85f, 0.95f, 0.93f));
                    UiKit.Place(lane.cells[f].rectTransform, new Vector2(0f, 1f), new Vector2(232f + f * 58f, y), new Vector2(f == 4 ? 70f : 56f, 42f));
                }
                lane.total = Look.Text(board.transform, "", 29, Look.Yellow, TextAnchor.MiddleRight);
                UiKit.Place(lane.total.rectTransform, new Vector2(0f, 1f), new Vector2(530f, y), new Vector2(70f, 42f));
            }
            _divider = Look.Image(ScreenRoot, "Divider", UiKit.Rounded, new Color(0.02f, 0.1f, 0.09f, 1f));
            UiKit.Place(_divider.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 3000f));
            for (int p = 0; p < 2; p++)
            {
                _calls[p] = Look.Text(ScreenRoot, "", 64, Color.white);
                var outline = _calls[p].gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.03f, 0.2f, 0.17f, 0.9f);
                outline.effectDistance = new Vector2(4f, -4f);
            }
        }

        void Refresh()
        {
            var marks = new string[_frames];
            int best = 0;
            foreach (var lane in _lanes)
            {
                lane.sum = lane.sheet.Read(marks);
                best = Mathf.Max(best, lane.sum);
                lane.nameText.text = lane.name;
                lane.total.text = lane.sum.ToString();
                for (int f = 0; f < lane.cells.Length; f++)
                {
                    lane.cells[f].text = f >= _frames ? "" : marks[f] != "" ? marks[f] : "·";
                    lane.cells[f].color = f < _frames && marks[f].Contains("X") ? Look.Yellow : f < _frames && marks[f].Contains("/") ? Look.TealBright : new Color(0.85f, 0.95f, 0.93f);
                }
                lane.nameText.color = lane.Human ? Color.Lerp(PlayersView.Colors[lane.player], Color.white, 0.45f) : Color.white;
            }
            foreach (var lane in _lanes) lane.row.color = new Color(1f, 1f, 1f, best > 0 && lane.sum == best ? 0.18f : 0f);
        }

        void Call(int p, string text, Color color, float seconds, int size = 64)
        {
            if (p < 0) return;
            _calls[p].text = text;
            _calls[p].color = color;
            _calls[p].fontSize = size;
            _callUntil[p] = Time.time + seconds;
        }

        // ---------- Who bowls where ----------

        void Seat(bool versus)
        {
            Versus = versus;
            int rival = 0;
            float skill = Rivals.Skill("Kuglanje");
            foreach (var r in _rivals) if (r != null) r.gameObject.SetActive(false);
            foreach (var lane in _lanes)
            {
                lane.player = lane.index == 1 ? 0 : lane.index == 2 && versus ? 1 : -1;
                if (lane.Human)
                {
                    lane.name = NameOf(lane.player);
                    lane.person = _people[lane.player];
                    lane.body = BodyOf(lane.player);
                    lane.placed = false;
                }
                else
                {
                    // The strongest on the lane beside the player; the others are the ones before them on the ladder.
                    int order = lane.index == 2 ? 0 : lane.index == 0 ? 1 : 2;
                    bool woman = order == 1;
                    lane.name = Rivals.Other("Kuglanje", order, woman);
                    lane.skill = Mathf.Clamp01(skill - order * 0.12f);
                    lane.person = _rivals[woman ? 1 : rival++ == 0 ? 0 : 2];
                    lane.body = null;
                    lane.puppet = new Puppet();
                }
                if (lane.person != null) lane.person.gameObject.SetActive(true);
            }
            if (_people[1] != null) _people[1].gameObject.SetActive(versus);
            Stage.View.rect = versus ? new Rect(0f, 0f, 0.5f, 1f) : new Rect(0f, 0f, 1f, 1f);
            Stage.View.fieldOfView = versus ? 50f : 42f;
            _second.rect = new Rect(0.5f, 0f, 0.5f, 1f);
            _second.fieldOfView = 50f;
            _second.gameObject.SetActive(versus);
            _divider.gameObject.SetActive(versus);
            for (int p = 0; p < 2; p++)
                UiKit.Place(_calls[p].rectTransform, new Vector2(versus ? (p == 0 ? 0.25f : 0.75f) : 0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(versus ? 900f : 1500f, 90f));
            Refresh();
        }

        protected override void OnPlayersChosen()
        {
            HidePlayerScores();
            ShowScorePanel(false);
            Seat(PlayerCount > 1);
        }

        protected override void OnRoundStart()
        {
            ArcadeSfx.Crowd(0.08f);
            foreach (var lane in _lanes)
            {
                if (lane == null) continue;
                Replay.Track(lane.ball);
                if (lane.pins != null) foreach (var pin in lane.pins) Replay.Track(pin);
            }
            _frames = Session.Current is Session.Mode.Party or Session.Mode.Tournament or Session.Mode.TimeAttack ? 3 : 5;
            _overAt = -1f;
            _rivalNote = "";
            foreach (var lane in _lanes)
            {
                lane.sheet = new BowlingSheet(_frames);
                lane.deck.Rack();
                Aim(lane);
                lane.wait += Random.Range(0f, 1.5f);
            }
            Refresh();
            ShowBanner(Versus ? $"{NameOf(0)}  vs  {NameOf(1)}" : $"{LaneOf(1).name}\n<size=44>glavni protivnik  ·  {_frames} okvira</size>", Look.Orange, 2.4f);
            FileLog.Write($"[Bowling] {(Versus ? "two players" : "one player")}, {_frames} frames, rivals' skill {Rivals.Skill("Kuglanje"):0.00}");
        }

        void Go(Lane lane, Step step)
        {
            lane.step = step;
            lane.since = 0f;
        }

        void Aim(Lane lane)
        {
            Go(lane, Step.Aim);
            lane.gutter = lane.scored = false;
            lane.lowAt[0] = lane.lowAt[1] = -9f;
            lane.wait = Random.Range(1.2f, 2.6f);
            if (lane.Human)
                Call(lane.player, lane.sheet.ball == 0 || lane.sheet.standing == 10 ? $"OKVIR {lane.sheet.frame + 1}" : $"JOŠ {lane.sheet.standing}: pokupi ih!", Look.Yellow, 1.6f, 52);
        }

        // ---------- A frame ----------

        protected override void OnPlay(float dt)
        {
            bool all = true;
            foreach (var lane in _lanes)
            {
                lane.since += dt;
                switch (lane.step)
                {
                    case Step.Aim:
                        if (lane.Human) Swing(lane);
                        else if (lane.since > lane.wait && !Ahead(lane)) Go(lane, Step.Approach);
                        break;
                    case Step.Approach:
                        if (lane.since > 1.15f) BrainThrow(lane);
                        break;
                    case Step.Roll: Roll(lane, dt); break;
                    case Step.Pins:
                        lane.deck.Run(dt);
                        if (lane.deck.struck > 0) ArcadeSfx.Play(ArcadeSfx.Click, Mathf.Clamp01(0.35f + lane.deck.struck * 0.2f) * (lane.Human ? 1f : 0.3f), Random.Range(0.55f, 0.8f));
                        if (lane.since > 1.6f && !lane.scored) Score_(lane);
                        if (lane.since > Watch) Go(lane, lane.sheet.Done ? Step.Done : Step.Clear);
                        break;
                    case Step.Clear:
                        if (lane.since > Reset * 0.55f && lane.before == 0) { lane.deck.Rack(); lane.before = 1; }
                        else if (lane.since > Reset * 0.55f && lane.before == 2) { lane.deck.Clear(); lane.before = 1; }
                        if (lane.since > Reset) Aim(lane);
                        break;
                }
                all &= lane.step == Step.Done;
            }
            if (all && _overAt < 0f) Finish();
            if (_overAt >= 0f && Time.time > _overAt) FinishRound();
        }

        /// <summary>The computer does not run away from the players: at most one frame ahead of the slowest.</summary>
        bool Ahead(Lane lane)
        {
            foreach (var other in _lanes)
                if (other.Human && !other.sheet.Done && lane.sheet.frame > other.sheet.frame) return true;
            return false;
        }

        /// <summary>The player's arm: low beside or behind the body, then up in front. The ball leaves as the hand passes the hip.</summary>
        void Swing(Lane lane)
        {
            var body = lane.body;
            if (lane.since > ShotClock)
            {
                Call(lane.player, "ISTEKLO VRIJEME", Look.Coral, 1.4f);
                FileLog.Write($"[Bowling] P{lane.player + 1} did not throw in time");
                lane.before = lane.deck.Standing;
                lane.gutter = true;
                lane.ballAt = new Vector3(lane.x, -2f, BowlingHall.LaneEnd);
                Go(lane, Step.Pins);
                return;
            }
            if (!body.Visible || body.Doubtful || lane.since < 0.7f || body.Frame == lane.frame) return;
            lane.frame = body.Frame;
            for (int side = 0; side < 2; side++)
            {
                Vector3 h = body.Hand(side), v = body.Motion.HandVelocity(side);
                h.z = body.Forward(side);
                if (h.y < body.Hips.y - 0.06f)
                {
                    // The lowest place of the swing is where its way is measured from.
                    if (Time.time - lane.lowAt[side] > 0.3f) lane.peak[side] = 0f;
                    lane.lowAt[side] = Time.time;
                    lane.low[side] = h;
                    lane.peak[side] = Mathf.Max(lane.peak[side], new Vector2(v.y, v.z).magnitude);
                    if (v.y > 0.3f) lane.hand = side;
                    continue;
                }
                if (Time.time - lane.lowAt[side] > 0.45f) continue;
                lane.peak[side] = Mathf.Max(lane.peak[side], new Vector2(v.y, v.z).magnitude);
                Vector3 way = h - lane.low[side];
                if (h.y < body.Hips.y + 0.06f || v.y < 0.4f || way.y < 0.16f || lane.peak[side] < 1.2f) continue;
                lane.hand = side;
                // The arm swings a little inwards by itself: only more than that counts.
                float across = Dead(way.x / Mathf.Max(way.magnitude, 0.3f), 0.18f), late = Dead(v.x / Mathf.Max(lane.peak[side], 1f), 0.25f);
                float speed = Mathf.Lerp(5.6f, 10.5f, Mathf.InverseLerp(1.2f, 4.2f, lane.peak[side]));
                float help = Prefs.Difficulty == 0 ? 0.45f : Prefs.Difficulty == 1 ? 0.15f : 0f;
                float target = Pocket(lane), angle = across * 0.055f;
                float ends = lane.at + angle * BowlingHall.HeadPin + late * 0.35f;
                if (Mathf.Abs(target - ends) < 0.4f) angle += (target - ends) * help / BowlingHall.HeadPin;
                Throw(lane, angle, late * 0.35f, speed);
                PoseRecorder.Action("bowl");
                FileLog.Write($"[Bowling] P{lane.player + 1} {(side == 0 ? "left" : "right")} arm {lane.peak[side]:0.0} m/s, across {across:0.00}, late {late:0.00}: from {lane.at:0.00}, {angle * 57.3f:0.0}°, curve {lane.curve:0.00} m, ball {speed * 3.6f:0} km/h");
                return;
            }
        }

        static float Dead(float value, float zone) => Mathf.Sign(value) * Mathf.Max(0f, Mathf.Abs(value) - zone) / (1f - zone);

        /// <summary>Where a good ball meets the pins: just beside the head pin, or the middle of what is left.</summary>
        static float Pocket(Lane lane) => lane.deck.Standing == 10 ? (lane.hand == 1 ? 0.065f : -0.065f) : lane.deck.Middle;

        void BrainThrow(Lane lane)
        {
            float Off() => (Random.value + Random.value + Random.value - 1.5f) / 0.5f;
            float target = Pocket(lane) + Off() * Mathf.Lerp(0.2f, 0.045f, lane.skill);
            float curve = Mathf.Lerp(0f, -0.3f, lane.skill);
            Throw(lane, (target - lane.at - curve) / BowlingHall.HeadPin, curve, Mathf.Lerp(6f, 8.8f, lane.skill) + Off() * 0.4f);
        }

        void Throw(Lane lane, float angle, float curve, float speed)
        {
            lane.before = lane.deck.Standing;
            lane.speed = speed;
            lane.sideways = Mathf.Tan(angle);
            lane.curve = curve;
            lane.aim = lane.at;
            lane.ballAt = new Vector3(lane.at, PinDeck.BallRadius, 0f);
            lane.gutter = false;
            Go(lane, Step.Roll);
            ArcadeSfx.Play(ArcadeSfx.Thud, lane.Human ? 0.55f : 0.12f, 0.7f);
            if (lane.Human) _calls[lane.player].text = "";
        }

        void Roll(Lane lane, float dt)
        {
            float z = lane.ballAt.z + lane.speed * dt, k = z / BowlingHall.HeadPin;
            float x = lane.gutter ? lane.ballAt.x : lane.aim + lane.sideways * z + lane.curve * k * k * k;
            if (!lane.gutter && Mathf.Abs(x) > BowlingHall.LaneWidth * 0.5f)
            {
                lane.gutter = true;
                x = Mathf.Sign(x) * (BowlingHall.LaneWidth + BowlingHall.Gutter) * 0.5f;
                ArcadeSfx.Play(ArcadeSfx.Thud, lane.Human ? 0.5f : 0.1f, 0.5f);
                if (lane.Human) Call(lane.player, "KANAL!", Look.Coral, 1.3f);
            }
            lane.ballAt = new Vector3(x, lane.gutter ? 0.03f : PinDeck.BallRadius, z);
            if (z < BowlingHall.HeadPin - 0.4f) return;
            if (!lane.gutter) lane.deck.Throw(x, lane.speed * (lane.sideways + 3f * lane.curve * k * k / BowlingHall.HeadPin), lane.speed);
            Go(lane, Step.Pins);
            if (lane.gutter) return;
            ArcadeSfx.Play(ArcadeSfx.BodyShot, lane.Human ? 0.8f : 0.2f, 1.5f);
            if (lane.Human) Shake(0.02f);
        }

        void Score_(Lane lane)
        {
            lane.scored = true;
            int fell = lane.before - lane.deck.Standing;
            bool first = lane.before == 10, all = lane.deck.Standing == 0, was = lane.sheet.ball > 0 && lane.before < 10;
            bool rerack = lane.sheet.Roll(fell);
            // What the pin machine does next: a new rack, or only what lies is swept away.
            lane.before = rerack ? 0 : 2;
            Refresh();
            FileLog.Write($"[Bowling] {lane.name}: {fell} of {(first ? 10 : lane.sheet.standing + fell)}{(all ? was ? ", spare" : ", strike" : "")}, sum {lane.sum}");
            if (!lane.Human)
            {
                lane.mood = all ? 1f : fell < 4 && first ? -1f : 0f;
                lane.moodUntil = Time.time + 1.8f;
                if (all && !was) { ArcadeSfx.Play(ArcadeSfx.Cheer, 0.25f); if (!Versus) Popup("STRIKE!", new Vector3(lane.x, 2.3f, 0.5f), Color.white, 44, 1.4f); }
                return;
            }
            int p = lane.player;
            AddPoints(p, fell * 10);
            if (all && !was)
            {
                AddCombo(p);
                AddPoints(p, 100 * Mathf.Min(ComboOf(p), 3));
                Call(p, ComboOf(p) > 1 ? $"STRIKE x{ComboOf(p)}!" : "STRIKE!", Look.Yellow, 1.8f, 96);
                Replay.Mark(new Vector3(lane.x, 0f, BowlingHall.HeadPin + 0.4f), ComboOf(p) > 1 ? $"STRIKE x{ComboOf(p)}" : "STRIKE", 1f + ComboOf(p), 0.55f, 0.2f, 4.2f, 6f);
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.9f);
                ArcadeSfx.Play(ArcadeSfx.Sting, 0.7f);
                Sparks.Burst(new Vector3(lane.x, 0.5f, BowlingHall.HeadPin), Look.Yellow, 40, 4f, 0.08f);
                return;
            }
            if (first || !all) { if (!first || fell < 7) BreakCombo(p); }
            if (all)
            {
                AddPoints(p, 50);
                Call(p, "SPARE!", Look.TealBright, 1.6f, 84);
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.6f);
            }
            else if (!lane.gutter) Call(p, fell == 0 ? "NIŠTA!" : fell.ToString(), fell == 0 ? Look.Coral : Color.white, 1.3f, 84);
        }

        // ---------- The end ----------

        int Place(Lane lane)
        {
            int place = 1;
            foreach (var other in _lanes) if (other.sum > lane.sum) place++;
            return place;
        }

        void Finish()
        {
            _overAt = Time.time + 3.6f;
            Refresh();
            Lane best = _lanes[0];
            foreach (var lane in _lanes) if (lane.sum > best.sum || (lane.sum == best.sum && lane.Human)) best = lane;
            bool won = Place(LaneOf(0)) == 1;
            if (!Versus)
            {
                _rivalNote = Rivals.Book("Kuglanje", won, false);
                AddPoints(0, won ? 300 : Place(LaneOf(0)) == 2 ? 120 : 0);
            }
            foreach (var lane in _lanes) if (!lane.Human) { lane.mood = lane == best ? 1f : -0.5f; lane.moodUntil = Time.time + 9f; }
            ShowBanner($"POBJEDNIK\n<size=60>{best.name}  ·  {best.sum}</size>", best.Human ? Look.Yellow : Look.Coral, 3.4f);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 1f);
            FileLog.Write($"[Bowling] End: {string.Join(", ", System.Array.ConvertAll(_lanes, l => $"{l.name} {l.sum}"))}");
        }

        protected override void OnRoundEnd()
        {
            ArcadeSfx.Crowd(0.04f);
            foreach (var call in _calls) call.text = "";
            for (int p = 0; p < 2; p++) { _insets[p].gameObject.SetActive(false); _frames_[p].gameObject.SetActive(false); }
        }

        protected override int Winner() => LaneOf(0).sum > LaneOf(1).sum ? 0 : LaneOf(1).sum > LaneOf(0).sum ? 1 : -1;

        string Line(Lane l) => $"{l.name} {l.sum}";
        string Marks(Lane l) => $"strikeova {l.sheet.strikes}, spareova {l.sheet.spares}";

        protected override string ResultText(bool record, int best)
        {
            var me = LaneOf(0);
            var order = (Lane[])_lanes.Clone();
            System.Array.Sort(order, (a, b) => b.sum.CompareTo(a.sum));
            return $"{Place(me)}. MJESTO|{string.Join("  ·  ", System.Array.ConvertAll(order, Line))}\n{Marks(me)}{(_rivalNote != "" ? $"  ·  {_rivalNote}" : "")}";
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return $"{(winner < 0 ? "NERIJEŠENO" : $"{NameOf(winner)} POBJEĐUJE")}|{Line(LaneOf(0))}  ·  {Marks(LaneOf(0))}\n{Line(LaneOf(1))}  ·  {Marks(LaneOf(1))}";
        }

        // ---------- What is seen ----------

        protected override void OnAnyFrame(float dt)
        {
            if (Paused) return;
            foreach (var lane in _lanes)
            {
                if (lane.Human) Player(lane, dt);
                else Rival(lane, dt);
                Things(lane, dt);
            }
            for (int p = 0; p < 2; p++)
            {
                if (Time.time > _callUntil[p] && _calls[p].text != "") _calls[p].text = "";
                var lane = LaneOf(p);
                bool aiming = Current == Phase.Play && lane.Human && lane.step == Step.Aim;
                _guides[p].gameObject.SetActive(aiming);
                if (!aiming) continue;
                _guides[p].position = new Vector3(lane.x + lane.at, 0.004f, 2.4f);
                _guides[p].localScale = new Vector3(0.035f, 4.2f, 1f);
            }
            Cameras(dt);
            _lanes[0].row.transform.parent.gameObject.SetActive(Current is Phase.Play or Phase.Countdown);
        }

        void Player(Lane lane, float dt)
        {
            var body = lane.body;
            Vector3 hips = new Vector3(body.Visible ? body.Hips.x : lane.home, 0f, 0f);
            if (body.Visible)
            {
                if (!lane.placed) { lane.home = hips.x; lane.placed = true; }
                // Past the edge of the lane the middle comes along, so nobody runs out of room.
                lane.home = Mathf.Clamp(lane.home, hips.x - 0.7f, hips.x + 0.7f);
                float at = Mathf.Clamp((hips.x - lane.home) * 0.65f, -0.43f, 0.43f);
                if (lane.step is Step.Aim or Step.Done || Current != Phase.Play) lane.at = Mathf.Lerp(lane.at, at, 1f - Mathf.Exp(-dt / 0.08f));
            }
            var person = lane.person;
            if (person == null) return;
            person.source = body;
            person.pose = null;
            person.yaw = 360f;
            person.turnPivot = hips;
            person.offset = new Vector3(lane.x + lane.at - (lane.hand == 1 ? 0.18f : -0.18f), 0f, -0.45f) - hips;
        }

        void Rival(Lane lane, float dt)
        {
            var q = lane.puppet;
            if (lane.step == Step.Aim) lane.at = Mathf.MoveTowards(lane.at, Mathf.Clamp(Pocket(lane) * 0.5f + 0.16f, -0.4f, 0.4f), dt * 0.5f);
            float z = -2.3f, dip = 0.03f, bend = 0.06f, stride = 0f, follow = 0.1f;
            Vector3 left = new Vector3(-0.05f, 1.02f, 0.32f), right = new Vector3(0.12f, 1f, 0.33f);
            bool play = Current == Phase.Play;
            if (play && lane.step == Step.Approach)
            {
                // Four steps to the line; the ball goes back and then through.
                float t = lane.since / 1.15f;
                z = Mathf.Lerp(-2.3f, -0.45f, t);
                stride = 1.7f;
                float swing = Mathf.InverseLerp(0.25f, 0.62f, t), through = Mathf.InverseLerp(0.68f, 1f, t);
                right = Vector3.Lerp(new Vector3(0.2f, 0.95f, 0.3f), new Vector3(0.24f, 0.95f, -0.5f), Mathf.SmoothStep(0f, 1f, swing));
                if (through > 0f) right = new Vector3(0.22f, Mathf.Lerp(0.95f, 0.5f, Mathf.Sin(through * Mathf.PI * 0.5f)), Mathf.Lerp(-0.5f, 0.25f, through));
                left = Vector3.Lerp(left, new Vector3(-0.55f, 1.1f, 0f), swing);
                dip = Mathf.Lerp(0.05f, 0.25f, t);
                bend = Mathf.Lerp(0.08f, 0.35f, t);
                follow = 0.03f;
            }
            else if (play && lane.step == Step.Roll)
            {
                z = -0.45f;
                right = new Vector3(0.08f, 1.65f, 0.45f);
                left = new Vector3(-0.5f, 1.05f, -0.05f);
                dip = Mathf.Lerp(0.25f, 0.06f, lane.since);
                bend = Mathf.Lerp(0.3f, 0.08f, lane.since);
                follow = 0.07f;
            }
            else if (Time.time < lane.moodUntil && lane.mood > 0f)
            {
                z = -0.8f;
                float hop = Mathf.Sin(Time.time * 9f) * 0.08f;
                right = new Vector3(0.28f, 2f + hop, 0.1f);
                left = new Vector3(-0.28f, 1.9f - hop, 0.1f);
            }
            else if (Time.time < lane.moodUntil && lane.mood < 0f)
            {
                z = -0.8f;
                right = new Vector3(0.12f, 1.62f, 0.12f);
                left = new Vector3(-0.12f, 1.62f, 0.12f);
                bend = 0.2f;
            }
            else if (play && lane.step is Step.Pins or Step.Clear or Step.Done) z = -1.2f;
            lane.handAt = Vector3.Lerp(lane.handAt, right, 1f - Mathf.Exp(-dt / follow));
            q.right = lane.handAt;
            q.left = Vector3.Lerp(q.left, left, 1f - Mathf.Exp(-dt / 0.09f));
            q.dip = Mathf.Lerp(q.dip, dip, 1f - Mathf.Exp(-dt / 0.08f));
            q.bend = Mathf.Lerp(q.bend, bend, 1f - Mathf.Exp(-dt / 0.08f));
            float move = Mathf.MoveTowards(q.position.z, z, dt * 2.6f);
            if (stride == 0f && Mathf.Abs(move - q.position.z) > 0.001f) stride = (move - q.position.z) / Mathf.Max(dt, 0.001f) * 0.6f;
            q.position = new Vector3(lane.x + lane.at - 0.2f, 0f, move);
            q.stride = Vector3.forward * stride;
            q.stanceWidth = 0.12f;
            q.stanceDepth = lane.step == Step.Roll ? 0.3f : 0.05f;
            q.Solve(dt);
            if (lane.person == null) return;
            lane.person.pose = q.joints;
            lane.person.yaw = 0f;
        }

        void Things(Lane lane, float dt)
        {
            Vector3 origin = new Vector3(lane.x, 0f, 0f);
            bool held = lane.step is Step.Aim or Step.Approach || Current != Phase.Play;
            lane.ball.gameObject.SetActive(held || (lane.step == Step.Roll || lane.step == Step.Pins) && lane.ballAt.y > -1f);
            if (held)
            {
                // In the hand: a little beyond the wrist.
                Vector3 wrist, elbow;
                if (lane.Human)
                {
                    int w = lane.hand == 0 ? BodySpace.LeftWrist : BodySpace.RightWrist, e = lane.hand == 0 ? BodySpace.LeftElbow : BodySpace.RightElbow;
                    Vector3 move = lane.person != null ? lane.person.offset : Vector3.zero;
                    wrist = lane.body.Shown(w) + move;
                    elbow = lane.body.Shown(e) + move;
                }
                else { wrist = lane.puppet.joints[16]; elbow = lane.puppet.joints[14]; }
                lane.ball.position = wrist + (wrist - elbow).normalized * 0.16f;
            }
            else
            {
                if (lane.step == Step.Pins && !lane.scored && !lane.gutter)
                {
                    lane.ballAt = new Vector3(lane.deck.ball.x, PinDeck.BallRadius, BowlingHall.HeadPin + lane.deck.ball.y);
                    if (!lane.deck.ballIn) lane.ballAt.y = -2f;
                }
                else if (lane.step == Step.Pins && lane.gutter && lane.ballAt.y > -1f)
                {
                    lane.ballAt.z += lane.speed * dt;
                    if (lane.ballAt.z > BowlingHall.LaneEnd) lane.ballAt.y = -2f;
                }
                lane.ball.position = origin + lane.ballAt;
                lane.ball.Rotate(lane.speed / PinDeck.BallRadius * Mathf.Rad2Deg * dt, 0f, -lane.curve * 400f * dt, Space.World);
            }
            // The machine: the bar comes down, sweeps back, and new pins are set down.
            float sweep = lane.step == Step.Clear ? lane.since / Reset : 0f;
            lane.sweeper.gameObject.SetActive(sweep > 0f && sweep < 0.62f);
            lane.sweeper.position = origin + new Vector3(0f, sweep < 0.15f ? Mathf.Lerp(0.9f, 0.17f, sweep / 0.15f) : 0.17f, BowlingHall.HeadPin - 0.25f + Mathf.Clamp01((sweep - 0.15f) / 0.38f) * 1.6f);
            float set = sweep > 0.55f ? Mathf.Lerp(0.8f, 0f, Mathf.SmoothStep(0f, 1f, (sweep - 0.55f) / 0.4f)) : 0f;
            float lift = sweep > 0f && sweep <= 0.55f ? Mathf.Lerp(0f, 0.8f, Mathf.Clamp01(sweep / 0.15f)) : 0f;
            float bar = BowlingHall.HeadPin - 0.25f + Mathf.Clamp01((sweep - 0.15f) / 0.38f) * 1.6f;
            for (int i = 0; i < 10; i++)
            {
                var pin = lane.deck.pins[i];
                var t = lane.pins[i];
                float z = BowlingHall.HeadPin + pin.at.y;
                if (pin.down && sweep > 0.15f && z < bar) z = bar;
                bool show = !pin.gone && z < BowlingHall.LaneEnd;
                if (t.gameObject.activeSelf != show) t.gameObject.SetActive(show);
                if (!show) continue;
                // Falling, it turns about its foot and then lies on its side.
                Vector3 fall = new Vector3(pin.fall.x, 0f, pin.fall.y);
                t.position = origin + new Vector3(pin.at.x, pin.down ? Mathf.Sin(pin.tilt) * 0.055f : lift + set, z);
                t.rotation = pin.down ? Quaternion.AngleAxis(pin.tilt * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, fall)) : Quaternion.identity;
            }
        }

        void Cameras(float dt)
        {
            for (int p = 0; p < (Versus ? 2 : 1); p++)
            {
                var lane = LaneOf(p);
                Vector3 eye = new Vector3(lane.x + lane.at * 0.4f + (Versus ? 0f : 0.35f), 1.95f, -3.7f), look = new Vector3(lane.x + lane.at * 0.2f + (Versus ? 0f : 0.2f), 0.75f, 6f);
                float soft = 0.25f;
                bool rolling = Current == Phase.Play && lane.step is Step.Roll or Step.Pins && (lane.ballAt.z > 7f || lane.step == Step.Pins);
                if (Current == Phase.Play && lane.step is Step.Roll or Step.Pins)
                {
                    // Over the bowler's shoulder, looking down the lane after the ball.
                    eye = new Vector3(lane.x + lane.at * 0.4f, 1.75f, -2.9f);
                    look = new Vector3(lane.x, 0.45f, 10f);
                    soft = 0.4f;
                }
                else if (Current == Phase.Ready)
                {
                    eye = new Vector3(Mathf.Sin(Time.time * 0.25f) * 2.2f, 1.9f, 5f);
                    look = new Vector3(0f, 1f, -1.5f);
                }
                Inset(p, lane, rolling);
                if (_eye[p] == Vector3.zero || (Current == Phase.Countdown && _eye[p].z > 0f)) { _eye[p] = eye; _look[p] = look; }
                float f = 1f - Mathf.Exp(-dt / soft);
                _eye[p] = Vector3.Lerp(_eye[p], eye, f);
                _look[p] = Vector3.Lerp(_look[p], look, f);
                if (p == 0) PlaceCamera(_eye[0], _look[0]);
                else _second.transform.SetPositionAndRotation(_eye[1], Quaternion.LookRotation(_look[1] - _eye[1]));
            }
        }

        void Inset(int p, Lane lane, bool on)
        {
            var inset = _insets[p];
            if (inset.gameObject.activeSelf != on) { inset.gameObject.SetActive(on); _frames_[p].gameObject.SetActive(on); }
            if (!on) return;
            float left = Versus ? p * 0.5f + 0.27f : 0.7f, width = Versus ? 0.21f : 0.27f;
            var rect = new Rect(left, 0.41f, width, 0.34f); // below the menu button
            inset.rect = rect;
            _frames_[p].rect = new Rect(rect.x - 0.004f, rect.y - 0.007f, rect.width + 0.008f, rect.height + 0.014f);
            float z = Mathf.Clamp(lane.ballAt.y > -1f ? lane.ballAt.z - 2.6f : 99f, 10f, BowlingHall.HeadPin - 3.3f);
            inset.transform.SetPositionAndRotation(new Vector3(lane.x, 1.05f, z), Quaternion.LookRotation(new Vector3(lane.x, 0.15f, BowlingHall.HeadPin + 0.45f) - new Vector3(lane.x, 1.05f, z)));
        }

        // ---------- The simulated players ----------

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => 0f;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length && p < 2; p++)
            {
                var lane = LaneOf(p);
                if (!lane.Human || lane.body == null) continue;
                float hip = lane.body.Hips.x, middle = simulators.Length < 2 ? 0f : p == 0 ? -0.8f : 0.8f;
                float x = middle;
                Vector3 right = new Vector3(hip + 0.25f, 1.05f, 0.25f);
                if (Current == Phase.Play && lane.step == Step.Aim)
                {
                    x = Mathf.Clamp(lane.home + (Pocket(lane) + Mathf.Sin(lane.sheet.rolls.Count * 2.1f) * 0.05f) / 0.65f, middle - 0.45f, middle + 0.45f);
                    float t = lane.since - 1.4f;
                    // Down and back, then through and up; again if it was not seen.
                    if (t > 0f) right = Mathf.Repeat(t, 1.5f) < 0.75f ? new Vector3(hip + 0.24f, 0.62f, -0.3f) : new Vector3(hip + 0.22f, 1.55f, 0.45f);
                }
                BotDriver.Exact(simulators[p], new Vector3(hip - 0.22f, 1f, 0.15f), right, x, 0f, 1.2f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = string.Join(" | ", System.Array.ConvertAll(_lanes, l => $"{(l.Human ? "P" + (l.player + 1) : $"rival {l.skill:0.00}")} {l.sum} in {l.sheet.rolls.Count} balls ({l.sheet.strikes}X {l.sheet.spares}/ {l.sheet.gutters}-)"));
            bool ok = LaneOf(0).sum >= 25;
            if (Versus) ok &= LaneOf(1).sum >= 25;
            return ok;
        }
    }
}
