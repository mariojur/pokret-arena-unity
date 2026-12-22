using System.Linq;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Skok u dalj: three attempts each, for one or two players on two runways side by side. The player runs on the
    /// spot to speed up down the run-up, then jumps for real before the white take-off board. The faster the run,
    /// the higher the jump and the closer to the board, the longer the jump into the sand; a take-off right at the
    /// board is a bonus, and each attempt has its own wind. Running over the board without jumping is a foul.
    /// For two the longest jump wins.
    /// </summary>
    public sealed class JumpGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        const float Board = 20f, PitWidth = 3f, PitGap = 3.6f, EarliestTakeOff = 13f, FoulLine = 0.3f, JumpRise = 0.07f, Perfect = 0.5f;
        const int Attempts = 3;
        const string RecordKey = "jump.metres";

        enum Step { RunUp, Flight, Landed, Done }

        /// <summary>One jumper: their run-up, flight and results.</summary>
        sealed class Jumper
        {
            public readonly RunMeter meter = new RunMeter();
            public Step step;
            public float position, speed, flight, flightTime, takeOff, riseMax, jump, wait, wind, best, laneCentre;
            public int attempt, jumps, fouls, perfect;
            public readonly float[] results = new float[Attempts];
            public bool prompted;
            public Transform pit, mark;
            public Text label;
        }

        protected override bool ScoreRival => true;
        protected override string Title => "SKOK U DALJ";
        protected override bool TwoPlayers => true;
        // Players throw their arms up when they jump and when they land: no pause then.
        protected override bool HandsUpIsAMove => true;
        protected override bool HandsUpWanted => _jumpers[0].step != Step.RunUp || _jumpers[0].position > EarliestTakeOff;
        protected override string HowTo =>
            "Trči na mjestu da se zaletiš, a prije bijele daske\nSKOČI uvis! Brži zalet i skok bliže dasci = dalji skok.\nTri pokušaja; u dvoje pobjeđuje najdulji skok.";
        protected override Color Accent => Look.Yellow;
        protected override float RoundSeconds => 120f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Track);
        protected override Color[] HandColors => new[] { Look.Orange, Look.Orange };

        readonly Jumper[] _jumpers = { new Jumper(), new Jumper() };
        Transform _world;
        Text _toBoard;
        float _follow;

        public int Jumps => _jumpers[0].jumps + _jumpers[1].jumps;
        public int Fouls => _jumpers[0].fouls + _jumpers[1].fouls;
        public float Best => Mathf.Max(_jumpers[0].best, _jumpers[1].best);

        float PitX(int p) => PlayerCount > 1 ? (p == 0 ? -PitGap * 0.5f : PitGap * 0.5f) : 0f;

        protected override void Build()
        {
            // The whole stadium moves past the jumpers, as in the sprint.
            _world = Stage.transform;
            for (int p = 0; p < 2; p++) BuildPit(p);

            for (int p = 0; p < 2; p++)
            {
                var pill = Look.HudPill(ScreenRoot, "Attempt " + (p + 1), 26f);
                UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(p == 0 ? -250f : 250f, -160f), new Vector2(470f, 60f));
                _jumpers[p].label = Look.Text(pill.transform, "", 28, Color.white);
                UiKit.Fill(_jumpers[p].label.rectTransform);
            }
            _toBoard = Look.Text(ScreenRoot, "", 40, Look.Yellow);
            var outline = _toBoard.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.05f, 0.22f, 0.18f, 0.9f);
            outline.effectDistance = new Vector2(3f, -3f);
            UiKit.Place(_toBoard.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(900f, 60f));
            Cameras();
        }

        void BuildPit(int p)
        {
            var pit = new GameObject("Jump Pit " + (p + 1)).transform;
            pit.SetParent(_world, false);
            _jumpers[p].pit = pit;
            var white = Outdoor.Paint(Color.white, 0.3f);
            // The take-off board, with a band of plasticine past it that shows a foul.
            Outdoor.Solid("Board", Neon.Cube, white, pit, new Vector3(0f, 0.01f, Board - 0.1f), new Vector3(1.5f, 0.02f, 0.2f), null, false);
            Outdoor.Solid("Foul Band", Neon.Cube, Outdoor.Paint(new Color(0.85f, 0.3f, 0.3f), 0.3f), pit, new Vector3(0f, 0.012f, Board + 0.05f), new Vector3(1.5f, 0.02f, 0.1f), null, false);
            // A stripe of the player's colour down the run-up, so each knows their runway.
            var stripe = Outdoor.Paint(PlayersView.Colors[p], 0.3f);
            Outdoor.Solid("Lane Stripe", Neon.Cube, stripe, pit, new Vector3(0f, 0.008f, Board * 0.5f), new Vector3(0.12f, 0.01f, Board - 1f), null, false);
            // The sand pit: a long tray of warm sand with a wooden edge, starting a metre past the board.
            var sand = Props.Ground("coast_sand_01", new Vector2(PitWidth, 11f), 2.5f, new Color(1.08f, 1.02f, 0.92f)) ?? Outdoor.Paint(new Color(0.93f, 0.8f, 0.56f), 0.05f);
            Outdoor.Solid("Sand", Neon.Cube, sand, pit, new Vector3(0f, 0.02f, Board + 1f + 5.5f), new Vector3(PitWidth, 0.04f, 11f), null, false);
            var wood = Outdoor.Paint(new Color(0.6f, 0.42f, 0.25f), 0.3f);
            foreach (float x in new[] { -PitWidth * 0.5f - 0.05f, PitWidth * 0.5f + 0.05f })
                Outdoor.Solid("Edge", Neon.Cube, wood, pit, new Vector3(x, 0.05f, Board + 6.5f), new Vector3(0.1f, 0.1f, 11.1f), null, false);
            // Distance marks on the outer side of the pit, every metre, with numbers from 3 to 9.
            float side = p == 0 ? -1f : 1f;
            for (int m = 3; m <= 9; m++)
            {
                float z = Board + m;
                Outdoor.Solid("Mark", Neon.Cube, white, pit, new Vector3(side * 1.8f, 0.05f, z), new Vector3(0.5f, 0.02f, 0.05f), null, false);
                Outdoor.Solid("Sign", Neon.Cube, Outdoor.Paint(Look.Teal, 0.4f), pit, new Vector3(side * 2.15f, 0.35f, z), new Vector3(0.05f, 0.5f, 0.5f), null, false);
                var label = new GameObject("Number").AddComponent<TextMesh>();
                label.transform.SetParent(pit, false);
                label.transform.localPosition = new Vector3(side * 2.1f, 0.36f, z);
                label.transform.localRotation = Quaternion.Euler(0f, side < 0f ? 90f : -90f, 0f);
                label.text = m.ToString();
                label.font = Look.Heavy;
                label.GetComponent<MeshRenderer>().sharedMaterial = Look.Heavy.material;
                label.fontSize = 64;
                label.characterSize = 0.06f;
                label.anchor = TextAnchor.MiddleCenter;
                label.color = Color.white;
            }
            // Where the player lands: a dent in the sand with a flag of the player's colour.
            var mark = new GameObject("Landing").transform;
            mark.SetParent(pit, false);
            Outdoor.Solid("Dent", Neon.Cylinder, Outdoor.Paint(new Color(0.8f, 0.66f, 0.42f), 0.05f), mark, new Vector3(0f, 0.04f, 0f), new Vector3(0.5f, 0.005f, 0.3f), null, false);
            Outdoor.Solid("Flag Pole", Neon.Cylinder, white, mark, new Vector3(side * 1.4f, 0.4f, 0f), new Vector3(0.03f, 0.4f, 0.03f), null, false);
            Outdoor.Solid("Flag", Neon.Cube, Outdoor.Paint(p == 0 ? Look.Orange : PlayersView.Colors[1], 0.3f), mark, new Vector3(side * 1.25f, 0.7f, 0f), new Vector3(0.28f, 0.18f, 0.02f), null, false);
            mark.gameObject.SetActive(false);
            _jumpers[p].mark = mark;
        }

        void Cameras()
        {
            if (PlayerCount > 1) PlaceCamera(new Vector3(0f, 2.6f, -5.6f), new Vector3(0f, 1f, 6f));
            else PlaceCamera(new Vector3(-1.2f, 2f, -4.4f), new Vector3(0.4f, 1.1f, 6f));
        }

        protected override void OnPlayersChosen()
        {
            bool two = PlayerCount > 1;
            for (int p = 0; p < 2; p++)
            {
                _jumpers[p].pit.localPosition = new Vector3(PitX(p), 0f, 0f);
                _jumpers[p].label.transform.parent.gameObject.SetActive(p == 0 || two);
            }
            _jumpers[1].pit.gameObject.SetActive(two);
            var first = (RectTransform)_jumpers[0].label.transform.parent;
            first.anchoredPosition = new Vector2(two ? -250f : 0f, two ? -160f : -232f);
            Cameras();
        }

        protected override void OnRoundStart()
        {
            for (int p = 0; p < 2; p++)
            {
                var j = _jumpers[p];
                j.attempt = j.jumps = j.fouls = j.perfect = 0;
                j.best = 0f;
                for (int i = 0; i < Attempts; i++) j.results[i] = -1f;
                if (p < PlayerCount) NewAttempt(p);
                else j.step = Step.Done;
            }
            _follow = 0f;
        }

        void NewAttempt(int p)
        {
            var j = _jumpers[p];
            j.step = Step.RunUp;
            j.position = j.speed = 0f;
            j.prompted = false;
            j.meter.Reset();
            // Each attempt has its own wind, as on a real track: a tailwind helps a little.
            j.wind = Mathf.Round(Random.Range(-1.5f, 2f) * 10f) / 10f;
            AvatarOf(p).offset = Vector3.zero;
            j.mark.gameObject.SetActive(false);
            Labels();
        }

        protected override void OnPlay(float dt)
        {
            bool allDone = true;
            for (int p = 0; p < PlayerCount; p++)
            {
                var j = _jumpers[p];
                switch (j.step)
                {
                    case Step.RunUp: RunUp(p, dt); break;
                    case Step.Flight: Fly(p, dt); break;
                    case Step.Landed:
                        j.wait -= dt;
                        if (j.wait <= 0f)
                        {
                            j.attempt++;
                            if (j.attempt >= Attempts)
                            {
                                j.step = Step.Done;
                                Labels();
                            }
                            else NewAttempt(p);
                        }
                        break;
                }
                allDone &= j.step == Step.Done;
            }
            Place(dt);
            if (allDone) FinishRound();
        }

        void RunUp(int p, float dt)
        {
            var j = _jumpers[p];
            var body = BodyOf(p);
            j.meter.Update(body, dt);
            j.speed = j.meter.Speed;
            j.position += j.speed * dt;
            float left = Board - j.position;
            if (!j.prompted && left < 4f)
            {
                j.prompted = true;
                ShowBanner(PlayerCount > 1 ? $"{NameOf(p)}: SKOČI!" : "SKOČI!", Look.Orange, 1f);
                ArcadeSfx.Play(ArcadeSfx.Go, 0.6f);
            }
            if (p == 0 || PlayerCount > 1) BoardText();
            // A jump: the hips rise clearly above standing height.
            if (j.position > EarliestTakeOff && body.Visible && body.Rise > JumpRise)
            {
                TakeOff(p);
                return;
            }
            if (j.position > Board + FoulLine)
            {
                j.fouls++;
                j.results[j.attempt] = 0f;
                Popup(PlayerCount > 1 ? $"{NameOf(p)}: PRESTUP!" : "PRESTUP!", new Vector3(PitX(p), 2f, 2f), Look.Coral, 90, 1.4f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.7f);
                j.step = Step.Landed;
                j.wait = 2f;
                Labels();
            }
        }

        void BoardText()
        {
            string text = "";
            for (int p = 0; p < PlayerCount; p++)
            {
                var j = _jumpers[p];
                if (j.step != Step.RunUp) continue;
                float left = Board - j.position;
                if (left <= 0f) continue;
                string part = $"{(PlayerCount > 1 ? $"{p + 1}: " : "")}do daske {left:0.0} m";
                text = text.Length > 0 ? text + "     " + part : part;
            }
            _toBoard.text = text;
        }

        void TakeOff(int p)
        {
            var j = _jumpers[p];
            Pose.PoseRecorder.Action("jump");
            j.step = Step.Flight;
            j.takeOff = j.position;
            j.riseMax = BodyOf(p).Rise;
            j.flight = 0f;
            // How far, worked out now from the run-up speed; the height of the jump adds to it while rising.
            j.jump = JumpLength(j);
            j.flightTime = 0.55f + j.jump * 0.06f;
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.8f);
            if (Board - j.takeOff < Perfect)
            {
                j.perfect++;
                Popup("SAVRŠEN ODRAZ!", new Vector3(PitX(p), 2.3f, 2f), Look.Yellow, 60, 1.1f);
                ArcadeSfx.Play(ArcadeSfx.Pop, 0.6f, 1.3f);
            }
            BoardText();
        }

        static float JumpLength(Jumper j)
        {
            float spring = 0.85f + 0.3f * Mathf.Clamp01((j.riseMax - JumpRise) / 0.2f + 0.3f);
            float fromTakeOff = j.speed * 0.78f * spring + j.wind * 0.08f;
            // Measured from the board: jumping early loses what is left before it.
            return Mathf.Max(0.5f, fromTakeOff - Mathf.Max(0f, Board - j.takeOff));
        }

        void Fly(int p, float dt)
        {
            var j = _jumpers[p];
            var body = BodyOf(p);
            j.flight += dt;
            if (j.flight < 0.3f && body.Visible)
            {
                j.riseMax = Mathf.Max(j.riseMax, body.Rise);
                j.jump = JumpLength(j);
            }
            float k = Mathf.Clamp01(j.flight / j.flightTime);
            j.position = Mathf.Lerp(j.takeOff, Board + j.jump, k);
            if (k < 1f) return;
            // Landed in the sand.
            j.jumps++;
            j.results[j.attempt] = j.jump;
            bool best = j.jump > j.best;
            j.best = Mathf.Max(j.best, j.jump);
            int points = Mathf.RoundToInt(j.jump * 100f) + (Board - j.takeOff < Perfect ? 50 : 0);
            Vector3 at = new Vector3(PitX(p), 2f, 1.5f);
            AddScore(p, points, at, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, $"{j.jump:0.00} m");
            if (best && j.attempt > 0) ShowBanner(PlayerCount > 1 ? $"{NameOf(p)}: NAJBOLJI SKOK!" : "NAJBOLJI SKOK!", Look.Orange, 1.4f);
            if (PlayerCount > 1 && j.jump >= _jumpers[1 - p].best && _jumpers[1 - p].best > 0f) ArcadeSfx.Play(ArcadeSfx.Cheer, 0.5f);
            Sparks.Dust(new Vector3(PitX(p), 0.1f, 0.2f), new Color(0.76f, 0.63f, 0.43f), 1.5f);
            ArcadeSfx.Play(ArcadeSfx.Thud, 0.9f);
            j.mark.localPosition = new Vector3(0f, 0f, Board + j.jump);
            j.mark.gameObject.SetActive(true);
            if (PlayerCount < 2 && j.jump > PlayerPrefs.GetFloat(RecordKey, 0f)) PlayerPrefs.SetFloat(RecordKey, j.jump);
            FileLog.Write($"[Jump] P{p + 1} attempt {j.attempt + 1}: speed {j.speed:0.0} m/s, take-off {Board - j.takeOff:0.00} m before the board, rise {j.riseMax:0.00}, wind {j.wind:+0.0;-0.0}, {j.jump:0.00} m");
            j.step = Step.Landed;
            j.wait = 2.6f;
            Labels();
        }

        void Place(float dt)
        {
            bool two = PlayerCount > 1;
            // The camera follows the jumper behind (for two), and the track moves past.
            float follow = two ? Mathf.Min(Shown(0), Shown(1)) : Shown(0);
            _follow = dt <= 0f || follow < _follow - 5f ? follow : Mathf.Lerp(_follow, follow, 1f - Mathf.Exp(-dt / 0.15f));
            _world.position = new Vector3(0f, 0f, -_follow);
            for (int p = 0; p < (two ? 2 : 1); p++)
            {
                var j = _jumpers[p];
                var avatar = AvatarOf(p);
                var body = BodyOf(p);
                if (avatar == null || body == null) continue;
                // Each jumper stays in the middle of their runway, wherever they stand in the room.
                if (body.Visible && dt > 0f) j.laneCentre = Mathf.Lerp(j.laneCentre, body.Hips.x, 1f - Mathf.Exp(-dt / 0.8f));
                float x = two ? PitX(p) - j.laneCentre : 0f;
                float k = j.step == Step.Flight ? Mathf.Clamp01(j.flight / j.flightTime) : 0f;
                float y = j.step == Step.Flight ? 4f * k * (1f - k) * (0.5f + j.jump * 0.06f) : 0f;
                avatar.offset = new Vector3(x, y, Shown(p) - _follow);
            }
        }

        /// <summary>Where a jumper is shown: after landing they stay in the sand.</summary>
        float Shown(int p) => _jumpers[p].step == Step.Done ? Mathf.Max(_jumpers[p].position, 0f) : _jumpers[p].position;

        void Labels()
        {
            for (int p = 0; p < 2; p++)
            {
                var j = _jumpers[p];
                string who = PlayerCount > 1 ? $"{NameOf(p)}: " : "";
                string attempt = j.step == Step.Done ? "GOTOVO" : $"SKOK {Mathf.Min(j.attempt + 1, Attempts)}/{Attempts}";
                string wind = j.step == Step.RunUp ? $" · vjetar {j.wind:+0.0;-0.0}" : "";
                j.label.text = $"{who}{attempt}{wind} · {(j.best > 0f ? $"{j.best:0.00} m" : "–")}";
            }
        }

        protected override int Winner()
        {
            float a = _jumpers[0].best, b = _jumpers[1].best;
            if (Mathf.Abs(a - b) < 0.005f) return -1;
            return a > b ? 0 : 1;
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") +
                   $"|{NameOf(0)}: {_jumpers[0].best:0.00} m   ·   {NameOf(1)}: {_jumpers[1].best:0.00} m";
        }

        protected override string ResultText(bool record, int best)
        {
            float top = PlayerPrefs.GetFloat(RecordKey, 0f);
            var j = _jumpers[0];
            return $"{j.best:0.00} m|{(record ? "NOVI REKORD!" : $"Rekord: {top:0.00} m")}  ·  savršenih odraza {j.perfect}";
        }

        // ---------- The simulated player: runs, then jumps a couple of metres before the board ----------

        bool BotRunning(int p) => Current == Phase.Play && _jumpers[p].step == Step.RunUp && _jumpers[p].position < Board - 1.4f - p * 0.6f;

        Vector3? Leg(int p, int side)
        {
            if (!BotRunning(p)) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * (4.6f - p * 0.4f) + side * Mathf.PI);
            return s < 0.2f ? (Vector3?)null : new Vector3(side == 0 ? 0.1f : -0.1f, -0.45f, -0.9f);
        }

        Vector3? Arm(int p, BodySpace body, int side)
        {
            if (Current != Phase.Play) return null;
            if (_jumpers[p].step != Step.RunUp || !BotRunning(p))
                return new Vector3(body.Shoulders.x + (side == 0 ? -0.3f : 0.3f), body.Shoulders.y + 0.35f, 0.3f);
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            return new Vector3(body.Shoulders.x + (side == 0 ? -0.25f : 0.25f), body.Shoulders.y - 0.3f - s * 0.15f, 0.3f);
        }

        float Lift(int p) => Current == Phase.Play && _jumpers[p].step == Step.RunUp && !BotRunning(p) ? 0.35f : 0f;

        public Vector3? BotLeg(int side) => Leg(0, side);
        public Vector3? BotHand(int side) => Arm(0, Body, side);
        public float? BotStep() => null;
        public float BotLift() => Lift(0);

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                int player = p;
                BotDriver.Drive(simulators[p], side => Arm(player, body, side), null, Lift(player), side => Leg(player, side));
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: " + string.Join("; ", Enumerable.Range(0, PlayerCount).Select(p =>
                $"P{p + 1} jumps {_jumpers[p].jumps}, fouls {_jumpers[p].fouls}, perfect {_jumpers[p].perfect}, best {_jumpers[p].best:0.00} m"));
            bool ok = true;
            for (int p = 0; p < PlayerCount; p++) ok &= _jumpers[p].jumps >= 2 && _jumpers[p].best > 3f;
            return ok;
        }
    }
}
