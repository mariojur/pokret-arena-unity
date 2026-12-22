using System.Linq;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Skok u vis: run on the spot down a short run-up and jump for real at the take-off mark. The faster the run
    /// and the higher the jump (both arms up helps), the higher the leap. Clear the bar and it goes up; three
    /// failures in a row at one height and the jumper is out. For two: two bars side by side, the higher clear wins.
    /// </summary>
    public sealed class HighJumpGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        const float RunUp = 12f, ZoneStart = 10.4f, Gap = 3.6f, JumpRise = 0.07f, StartHeight = 1.3f;
        const string RecordKey = "highjump.metres";

        enum Step { Run, Flight, Result, Out }

        sealed class Jumper
        {
            public readonly RunMeter meter = new RunMeter();
            public Step step;
            public float position, speed, flight, leap, height = StartHeight, best, wait, rise, laneCentre;
            public int fails, clears, firstTry, attempts;
            public bool cleared, arms;
            public Transform station, bar;
            public Text label;
        }

        protected override bool ScoreRival => true;
        protected override string Title => "SKOK U VIS";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override bool HandsUpWanted => true;
        protected override string HowTo =>
            "Trči na mjestu, a na bijeloj crti SKOČI što više, s obje ruke gore!\nPreskočiš li letvicu, ide više. Tri rušenja zaredom i gotovo.\nU dvoje pobjeđuje tko preskoči višu letvicu.";
        protected override Color Accent => Look.Sky;
        protected override float RoundSeconds => 120f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Track);
        protected override Color[] HandColors => new[] { Look.Orange, Look.Orange };

        readonly Jumper[] _jumpers = { new Jumper(), new Jumper() };
        Transform _world;
        float _follow;

        public int Clears => _jumpers[0].clears + _jumpers[1].clears;

        float StationX(int p) => PlayerCount > 1 ? (p == 0 ? -Gap * 0.5f : Gap * 0.5f) : 0f;

        protected override void Build()
        {
            _world = Stage.transform;
            for (int p = 0; p < 2; p++)
            {
                var j = _jumpers[p];
                j.station = new GameObject("Station " + (p + 1)).transform;
                j.station.SetParent(_world, false);
                var white = Outdoor.Paint(Color.white, 0.3f);
                // The take-off line, the landing mat, two stands and the bar.
                Outdoor.Solid("Take-off", Neon.Cube, white, j.station, new Vector3(0f, 0.01f, ZoneStart), new Vector3(1.4f, 0.02f, 0.08f), null, false);
                Outdoor.Solid("Lane", Neon.Cube, Outdoor.Paint(PlayersView.Colors[p], 0.3f), j.station, new Vector3(0f, 0.008f, RunUp * 0.5f), new Vector3(0.1f, 0.01f, RunUp - 1f), null, false);
                Outdoor.Solid("Mat", Neon.Cube, Outdoor.Paint(new Color(0.2f, 0.45f, 0.85f), 0.25f), j.station, new Vector3(0f, 0.3f, RunUp + 1.6f), new Vector3(3f, 0.6f, 2.2f));
                Outdoor.Solid("Mat Top", Neon.Cube, Outdoor.Paint(new Color(0.25f, 0.55f, 0.95f), 0.2f), j.station, new Vector3(0f, 0.61f, RunUp + 1.6f), new Vector3(2.9f, 0.02f, 2.1f), null, false);
                foreach (float x in new[] { -1.6f, 1.6f })
                    Outdoor.Solid("Stand", Neon.Cylinder, white, j.station, new Vector3(x, 1.25f, RunUp + 0.3f), new Vector3(0.06f, 1.25f, 0.06f));
                j.bar = Outdoor.Solid("Bar", Neon.Cylinder, Outdoor.Paint(new Color(1f, 0.82f, 0.2f), 0.4f), j.station, Vector3.zero, new Vector3(0.04f, 1.65f, 0.04f), Quaternion.Euler(0f, 0f, 90f)).transform;
                var pill = Look.HudPill(ScreenRoot, "Jumper " + (p + 1), 26f);
                UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(p == 0 ? -250f : 250f, -160f), new Vector2(470f, 60f));
                j.label = Look.Text(pill.transform, "", 28, Color.white);
                UiKit.Fill(j.label.rectTransform);
            }
            Cameras();
        }

        void Cameras()
        {
            if (PlayerCount > 1) PlaceCamera(new Vector3(0f, 2.6f, -5.4f), new Vector3(0f, 1.2f, 6f));
            else PlaceCamera(new Vector3(-1.6f, 1.9f, -4f), new Vector3(0.3f, 1.3f, 6f));
        }

        protected override void OnPlayersChosen()
        {
            bool two = PlayerCount > 1;
            for (int p = 0; p < 2; p++)
            {
                _jumpers[p].station.localPosition = new Vector3(StationX(p), 0f, 0f);
                _jumpers[p].station.gameObject.SetActive(p == 0 || two);
                _jumpers[p].label.transform.parent.gameObject.SetActive(p == 0 || two);
            }
            ((RectTransform)_jumpers[0].label.transform.parent).anchoredPosition = new Vector2(two ? -250f : 0f, two ? -160f : -232f);
            Cameras();
        }

        protected override void OnRoundStart()
        {
            for (int p = 0; p < 2; p++)
            {
                var j = _jumpers[p];
                j.height = StartHeight;
                j.best = 0f;
                j.fails = j.clears = j.firstTry = j.attempts = 0;
                if (p < PlayerCount) NewAttempt(p);
                else j.step = Step.Out;
            }
            _follow = 0f;
        }

        void NewAttempt(int p)
        {
            var j = _jumpers[p];
            j.step = Step.Run;
            j.position = j.speed = 0f;
            j.meter.Reset();
            j.bar.localPosition = new Vector3(0f, j.height, RunUp + 0.3f);
            j.bar.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Labels();
        }

        protected override void OnPlay(float dt)
        {
            bool all = true;
            for (int p = 0; p < PlayerCount; p++)
            {
                var j = _jumpers[p];
                switch (j.step)
                {
                    case Step.Run: Run(p, dt); break;
                    case Step.Flight: Fly(p, dt); break;
                    case Step.Result:
                        // A knocked bar falls to the mat.
                        if (!j.cleared) j.bar.localPosition = Vector3.MoveTowards(j.bar.localPosition, new Vector3(0f, 0.65f, RunUp + 1f), dt * 3f);
                        j.wait -= dt;
                        if (j.wait <= 0f)
                        {
                            if (j.fails >= 3)
                            {
                                j.step = Step.Out;
                                Labels();
                            }
                            else NewAttempt(p);
                        }
                        break;
                }
                all &= j.step == Step.Out;
            }
            Place(dt);
            if (all) FinishRound();
        }

        void Run(int p, float dt)
        {
            var j = _jumpers[p];
            var body = BodyOf(p);
            j.meter.Update(body, dt);
            j.speed = j.meter.Speed;
            j.position += j.speed * dt * 0.8f;
            if (j.position > ZoneStart - 1.2f && body.Visible && body.Rise > JumpRise)
            {
                TakeOff(p);
                return;
            }
            if (j.position > RunUp - 0.2f)
            {
                // Ran into the bar without jumping.
                j.attempts++;
                j.fails++;
                j.cleared = false;
                Popup(PlayerCount > 1 ? $"{NameOf(p)}: NIJE SKOČIO" : "NISI SKOČIO!", new Vector3(StationX(p), 2.2f, 2f), Look.Coral, 70, 1.2f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
                j.step = Step.Result;
                j.wait = 1.6f;
                Labels();
            }
        }

        void TakeOff(int p)
        {
            var j = _jumpers[p];
            var body = BodyOf(p);
            PoseRecorder.Action("jump");
            j.step = Step.Flight;
            j.flight = 0f;
            j.rise = body.Rise;
            j.arms = body.HandUp(0) && body.HandUp(1);
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.8f, 1.1f);
        }

        float Leap(Jumper j)
        {
            // From the run-up speed, the jump itself, both arms up; and a little lost when taking off too early.
            float early = Mathf.Max(0f, ZoneStart - 0.2f - j.position) * 0.12f;
            return 0.85f + Mathf.Clamp(j.speed, 0f, 7f) * 0.07f + Mathf.Clamp(j.rise - JumpRise, 0f, 0.35f) * 1.5f + (j.arms ? 0.07f : 0f) - early;
        }

        void Fly(int p, float dt)
        {
            var j = _jumpers[p];
            var body = BodyOf(p);
            j.flight += dt;
            // The highest point of the jump and arms up during the first moments count.
            if (j.flight < 0.3f && body.Visible)
            {
                j.rise = Mathf.Max(j.rise, body.Rise);
                j.arms |= body.HandUp(0) && body.HandUp(1);
            }
            j.leap = Leap(j);
            const float time = 0.9f;
            j.position = Mathf.Lerp(j.position, RunUp + 1.2f, dt * 3f);
            if (j.flight < time) return;
            j.attempts++;
            j.cleared = j.leap >= j.height;
            var at = new Vector3(StationX(p), j.height + 0.6f, 3f);
            var color = PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow;
            if (j.cleared)
            {
                j.clears++;
                bool first = j.fails == 0;
                if (first) j.firstTry++;
                j.best = j.height;
                int points = Mathf.RoundToInt(j.height * 100f) + (first ? 30 : 0);
                AddScore(p, points, at, color, $"{j.height:0.00} m! +{points}");
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.7f);
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.4f);
                Sparks.Burst(at, color, 40, 3f, 0.07f);
                if (PlayerCount < 2 && j.height > PlayerPrefs.GetFloat(RecordKey, 0f)) PlayerPrefs.SetFloat(RecordKey, j.height);
                j.fails = 0;
                j.height += j.height < 1.795f ? 0.1f : 0.05f;
            }
            else
            {
                j.fails++;
                Popup($"RUŠENJE ({j.fails}/3)", at, Look.Coral, 70, 1.2f);
                ArcadeSfx.Play(ArcadeSfx.Thud, 0.8f);
            }
            FileLog.Write($"[HighJump] P{p + 1} {(j.cleared ? "cleared" : "knocked")} {j.height:0.00} m: speed {j.speed:0.0}, rise {j.rise:0.00}, arms {j.arms}, leap {j.leap:0.00} m");
            j.step = Step.Result;
            j.wait = 2f;
            Labels();
        }

        void Place(float dt)
        {
            bool two = PlayerCount > 1;
            float follow = two ? Mathf.Min(_jumpers[0].position, _jumpers[1].position) : _jumpers[0].position;
            follow = Mathf.Min(follow, RunUp - 2f);
            _follow = dt <= 0f || follow < _follow - 4f ? follow : Mathf.Lerp(_follow, follow, 1f - Mathf.Exp(-dt / 0.15f));
            _world.position = new Vector3(0f, 0f, -_follow);
            for (int p = 0; p < (two ? 2 : 1); p++)
            {
                var j = _jumpers[p];
                var avatar = AvatarOf(p);
                var body = BodyOf(p);
                if (avatar == null || body == null) continue;
                if (body.Visible && dt > 0f) j.laneCentre = Mathf.Lerp(j.laneCentre, body.Hips.x, 1f - Mathf.Exp(-dt / 0.8f));
                float k = j.step == Step.Flight ? Mathf.Clamp01(j.flight / 0.9f) : 0f;
                float y = j.step == Step.Flight ? Mathf.Sin(k * Mathf.PI) * Mathf.Max(0.3f, j.leap - 0.85f) : 0f;
                avatar.offset = new Vector3(StationX(p) - (two ? j.laneCentre : j.laneCentre), y, j.position - _follow);
            }
        }

        void Labels()
        {
            for (int p = 0; p < 2; p++)
            {
                var j = _jumpers[p];
                string who = PlayerCount > 1 ? $"{NameOf(p)}: " : "";
                j.label.text = j.step == Step.Out ? $"{who}GOTOVO · {(j.best > 0f ? $"{j.best:0.00} m" : "–")}"
                    : $"{who}LETVICA {j.height:0.00} m · {"●●●".Substring(0, j.fails)}{"○○○".Substring(0, 3 - j.fails)}";
            }
        }

        protected override int Winner()
        {
            float a = _jumpers[0].best, b = _jumpers[1].best;
            if (Mathf.Abs(a - b) < 0.005f) return base.Winner();
            return a > b ? 0 : 1;
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{NameOf(0)}: {_jumpers[0].best:0.00} m   ·   {NameOf(1)}: {_jumpers[1].best:0.00} m";
        }

        protected override string ResultText(bool record, int best)
        {
            var j = _jumpers[0];
            float top = PlayerPrefs.GetFloat(RecordKey, 0f);
            return $"{j.best:0.00} m|{(j.best >= top && j.best > 0f ? "NOVI REKORD!" : $"Rekord: {top:0.00} m")}  ·  iz prve {j.firstTry}";
        }

        // ---------- The simulated players ----------

        bool Running(int p) => Current == Phase.Play && _jumpers[p].step == Step.Run && _jumpers[p].position < ZoneStart - 0.6f;

        Vector3? Leg(int p, int side)
        {
            if (!Running(p)) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI + p);
            return s < 0.2f ? (Vector3?)null : new Vector3(side == 0 ? 0.1f : -0.1f, -0.45f, -0.9f);
        }

        Vector3? Arm(int p, BodySpace body, int side)
        {
            if (Current != Phase.Play) return null;
            if (!Running(p)) return new Vector3(body.Shoulders.x + (side == 0 ? -0.2f : 0.2f), body.Shoulders.y + 0.6f, 0.2f);
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            return new Vector3(body.Shoulders.x + (side == 0 ? -0.25f : 0.25f), body.Shoulders.y - 0.3f - s * 0.15f, 0.3f);
        }

        float Lift(int p) => Current == Phase.Play && _jumpers[p].step == Step.Run && !Running(p) ? 0.35f : 0f;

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
                $"P{p + 1} attempts {_jumpers[p].attempts}, clears {_jumpers[p].clears}, best {_jumpers[p].best:0.00} m, now at {_jumpers[p].height:0.00} m"));
            bool ok = true;
            for (int p = 0; p < PlayerCount; p++) ok &= _jumpers[p].clears >= 2 && _jumpers[p].attempts >= 3;
            return ok;
        }
    }
}
