using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Sprint 100 m: the players run on the spot, lifting the knees, and the faster the steps, the faster their
    /// runner goes down the red track in the stadium. Each runner is a real 3D person copying their player.
    /// One player races a see-through rival at the pace of their record; two players race each other in
    /// neighbouring lanes. The time decides the points; the first over the line wins.
    /// </summary>
    public sealed class SprintGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        const float Length = 100f, Lane = 1.6f, Limit = 45f;
        const string RecordKey = "sprint.time";

        protected override string Title => "SPRINT 100 M";
        protected override string HowTo =>
            "Trči na mjestu što brže možeš!\nPodiži koljena visoko – što brži koraci, to brže trčiš.\nSam: pobijedi prozirnog suparnika.\nDvoje: utrka jedan protiv drugoga.";
        protected override Color Accent => Look.Coral;
        protected override float RoundSeconds => Limit;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Track);
        protected override Color[] HandColors => new[] { Look.Coral, Look.Coral };
        protected override bool TwoPlayers => true;

        readonly RunMeter[] _meters = { new RunMeter(), new RunMeter() };
        readonly float[] _distance = new float[2], _finishTime = new float[2], _laneCentre = new float[2];
        readonly bool[] _finished = new bool[2];
        Transform _world;
        Runner _rival;
        float _rivalDistance, _rivalSpeed, _time, _endAt = float.MaxValue, _follow;
        bool _rivalFinished;
        int _firstOver = -1;
        Image _bar, _youDot, _rivalDot;
        Text _metres, _speed;
        Transform[] _chevrons;

        public int Steps => _meters[0].Steps;
        public float FinishTime => _finished[0] ? _finishTime[0] : 0f;

        protected override void Build()
        {
            // The stadium moves past the players, who stay in front of the camera, each in the middle of a lane.
            _world = Stage.transform;
            var lines = new GameObject("Race Lines").transform;
            lines.SetParent(_world, false);
            var white = Outdoor.Paint(Color.white, 0.3f);
            Outdoor.Solid("Start", Neon.Cube, white, lines, new Vector3(0f, 0.006f, 0f), new Vector3(9.6f, 0.01f, 0.1f), null, false);
            // The finish: a chequered line and an arch over the lanes.
            for (int i = 0; i < 24; i++)
                Outdoor.Solid("Check", Neon.Cube, i % 2 == 0 ? white : Outdoor.Paint(new Color(0.1f, 0.1f, 0.12f)), lines,
                    new Vector3(-4.6f + i * 0.4f, 0.007f, Length), new Vector3(0.4f, 0.01f, 0.4f), null, false);
            var arch = Outdoor.Paint(Look.Teal, 0.4f);
            Outdoor.Solid("Arch Post", Neon.Cube, arch, lines, new Vector3(-5.2f, 2f, Length), new Vector3(0.3f, 4f, 0.3f));
            Outdoor.Solid("Arch Post", Neon.Cube, arch, lines, new Vector3(5.2f, 2f, Length), new Vector3(0.3f, 4f, 0.3f));
            Outdoor.Solid("Arch", Neon.Cube, Outdoor.Paint(Look.Orange, 0.4f), lines, new Vector3(0f, 4.1f, Length), new Vector3(10.7f, 0.8f, 0.3f));
            // Distance marks on the lane edge every ten metres.
            for (int m = 10; m < Length; m += 10)
                Outdoor.Solid("Mark", Neon.Cube, white, lines, new Vector3(-4.9f, 0.3f, m), new Vector3(0.05f, 0.6f, 0.05f), null, false);
            // Chevrons painted on the player's lane, which run past and show the speed (one player).
            var chevron = Outdoor.Paint(new Color(1f, 0.85f, 0.8f), 0.3f);
            _chevrons = new Transform[8];
            for (int i = 0; i < _chevrons.Length; i++)
            {
                var c = new GameObject("Chevron").transform;
                c.SetParent(transform, false);
                foreach (float side in new[] { -1f, 1f })
                    Outdoor.Solid("Arm", Neon.Cube, chevron, c, new Vector3(side * 0.2f, 0.004f, -0.12f), new Vector3(0.48f, 0.008f, 0.09f), Quaternion.Euler(0f, side * 35f, 0f), false);
                _chevrons[i] = c;
            }

            _rival = Runner.Wrap("Rival", transform, Opponent(1), Outdoor.Glass(new Color(0.55f, 0.85f, 1f), 0.45f, 0.5f), Outdoor.Glass(new Color(0.3f, 0.6f, 1f), 0.55f, 0.5f));

            // A tall progress bar on the right with the player and the rival (or player 2).
            var back = Look.Image(ScreenRoot, "Progress", Look.Round, Look.Hud, true);
            Look.Radius(back, 18f);
            UiKit.Place(back.rectTransform, new Vector2(1f, 0.5f), new Vector2(-70f, -40f), new Vector2(36f, 560f));
            _bar = Look.Image(back.transform, "Fill", Look.Round, Look.Coral, true);
            Look.Radius(_bar, 14f);
            _bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            _bar.rectTransform.anchorMax = new Vector2(1f, 0f);
            _bar.rectTransform.pivot = new Vector2(0.5f, 0f);
            _rivalDot = Look.Image(back.transform, "Rival", Look.Round, new Color(0.45f, 0.75f, 1f), true);
            Look.Radius(_rivalDot, 18f);
            _youDot = Look.Image(back.transform, "You", Look.Round, Color.white, true);
            Look.Radius(_youDot, 22f);
            var flag = Look.Text(back.transform, "CILJ", 24, Color.white);
            UiKit.Place(flag.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 26f), new Vector2(100f, 36f));

            var pill = Look.HudPill(ScreenRoot, "Distance", 26f);
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(620f, 60f));
            _metres = Look.Text(pill.transform, "", 34, Color.white);
            UiKit.Fill(_metres.rectTransform);
            _metres.supportRichText = true;
            var speedPill = Look.HudPill(ScreenRoot, "Speed", 26f);
            UiKit.Place(speedPill.rectTransform, new Vector2(0f, 0f), new Vector2(170f, 60f), new Vector2(240f, 60f));
            _speed = Look.Text(speedPill.transform, "", 30, Color.white);
            UiKit.Fill(_speed.rectTransform);
            PlaceCamera(new Vector3(0f, 2.1f, -4.2f), new Vector3(0f, 1.1f, 6f));
        }

        float LaneX(int player) => PlayerCount > 1 ? (player == 0 ? -Lane * 0.5f : Lane * 0.5f) : 0f;

        protected override void OnPlayersChosen()
        {
            bool two = PlayerCount > 1;
            _rival.gameObject.SetActive(!two);
            _rivalDot.color = two ? PlayersView.Colors[1] : new Color(0.45f, 0.75f, 1f);
            _youDot.color = two ? PlayersView.Colors[0] : Color.white;
        }

        protected override void OnRoundStart()
        {
            for (int p = 0; p < 2; p++)
            {
                _meters[p].Reset();
                _distance[p] = _finishTime[p] = 0f;
                _finished[p] = false;
                var body = BodyOf(p);
                _laneCentre[p] = body != null && body.Visible ? body.Hips.x : LaneX(p);
            }
            _rivalDistance = _time = _follow = 0f;
            _endAt = float.MaxValue;
            _rivalFinished = false;
            _firstOver = -1;
            float record = PlayerPrefs.GetFloat(RecordKey, 0f);
            // The rival runs the record time, or a steady 16 seconds (easier or harder with the setting).
            _rivalSpeed = Length / (record > 0f ? record : 16f / Prefs.Pace);
            Place(0f);
        }

        protected override void OnAnyFrame(float dt)
        {
            if (Current != Phase.Play) _rival.Run(0f, dt);
            if (Current != Phase.Play) Place(dt);
        }

        protected override void OnPlay(float dt)
        {
            _time += dt;
            for (int p = 0; p < PlayerCount; p++) RunPlayer(p, dt);
            bool allDone = true;
            for (int p = 0; p < PlayerCount; p++) allDone &= _finished[p];
            if (allDone && _endAt == float.MaxValue) _endAt = _time + 2.5f;
            if (_time >= _endAt) { _endAt = float.MaxValue; FinishRound(); }

            if (PlayerCount < 2 && !_rivalFinished)
            {
                _rivalDistance += _rivalSpeed * dt;
                if (_rivalDistance >= Length) { _rivalDistance = Length; _rivalFinished = true; }
            }
            _rival.Run(_rivalFinished || PlayerCount > 1 ? 0f : _rivalSpeed, dt);
            Place(dt);
        }

        void RunPlayer(int p, float dt)
        {
            var meter = _meters[p];
            if (_finished[p])
            {
                meter.Update(null, dt);
                return;
            }
            meter.Update(BodyOf(p), dt);
            _distance[p] += meter.Speed * dt;
            if (meter.Stepped) ArcadeSfx.Play(ArcadeSfx.Thud, 0.12f, Random.Range(1.5f, 1.8f));
            if (_distance[p] < Length) return;
            _distance[p] = Length;
            _finished[p] = true;
            _finishTime[p] = _time;
            bool first = _firstOver < 0;
            if (first) _firstOver = p;
            // One player wins against the rival; two players, the first over the line wins.
            bool won = PlayerCount > 1 ? first : !_rivalFinished;
            int points = Mathf.Max(100, Mathf.RoundToInt((30f - _finishTime[p]) * 100f)) + (won ? 300 : 0);
            Vector3 at = new Vector3(LaneX(p), 2.2f, 2f);
            AddScore(p, points, at, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, won ? (PlayerCount > 1 ? $"IGRAČ {p + 1} PRVI! +300" : "POBJEDA! +300") : null);
            ShowBanner(PlayerCount > 1 ? $"IGRAČ {p + 1}: {_finishTime[p]:0.00} s" : $"{_finishTime[p]:0.00} s", Look.Orange, 2f);
            ArcadeSfx.Play(ArcadeSfx.Combo, 0.8f);
            Sparks.Burst(at, Look.Yellow, 60, 4f, 0.08f);
            FileLog.Write($"[Sprint] Player {p + 1} finished in {_finishTime[p]:0.00} s with {meter.Steps} steps");
            if (PlayerCount < 2)
            {
                float record = PlayerPrefs.GetFloat(RecordKey, 0f);
                if (record <= 0f || _finishTime[p] < record) PlayerPrefs.SetFloat(RecordKey, _finishTime[p]);
            }
        }

        void Place(float dt)
        {
            bool two = PlayerCount > 1 && Current != Phase.Ready;
            // The camera follows the runner behind, so both stay in sight; the stadium moves past.
            float follow = two ? Mathf.Min(_distance[0], _distance[1]) : _distance[0];
            _follow = dt <= 0f ? follow : Mathf.Lerp(_follow, follow, 1f - Mathf.Exp(-dt / 0.2f));
            _world.position = new Vector3(two ? 0f : Lane * 0.5f, 0f, -_follow);
            _rival.transform.position = new Vector3(Lane, 0f, _rivalDistance - _follow);
            for (int p = 0; p < (two ? 2 : 1); p++)
            {
                var avatar = AvatarOf(p);
                var body = BodyOf(p);
                if (avatar == null || body == null) continue;
                // Each runner stays in the middle of their lane, wherever the player stands in the room.
                if (body.Visible && dt > 0f) _laneCentre[p] = Mathf.Lerp(_laneCentre[p], body.Hips.x, 1f - Mathf.Exp(-dt / 0.8f));
                float x = two ? LaneX(p) - _laneCentre[p] : 0f;
                avatar.offset = new Vector3(x, 0f, _distance[p] - _follow);
            }
            for (int i = 0; i < _chevrons.Length; i++)
            {
                float z = Mathf.Repeat(i * 3f - _distance[0], _chevrons.Length * 3f) - 4f;
                _chevrons[i].position = new Vector3(0f, 0f, z);
                _chevrons[i].gameObject.SetActive(!two && _distance[0] + z < Length - 1f);
            }
            float height = ((RectTransform)_bar.transform.parent).rect.height;
            _bar.rectTransform.sizeDelta = new Vector2(0f, Mathf.Max(36f, height * _distance[0] / Length));
            Dot(_youDot, _distance[0], 44f, height);
            Dot(_rivalDot, two ? _distance[1] : _rivalDistance, two ? 44f : 30f, height);
            if (two)
            {
                string Line(int p) => _finished[p] ? $"{_finishTime[p]:0.00} s" : $"{Mathf.FloorToInt(_distance[p])} m";
                _metres.text = $"<color=#{ColorUtility.ToHtmlStringRGB(PlayersView.Colors[0])}>IGRAČ 1: {Line(0)}</color>   ·   <color=#{ColorUtility.ToHtmlStringRGB(PlayersView.Colors[1])}>IGRAČ 2: {Line(1)}</color>";
                _speed.text = $"{_meters[0].Speed * 3.6f:0} · {_meters[1].Speed * 3.6f:0} km/h";
            }
            else
            {
                _metres.text = _finished[0] ? $"CILJ! {_finishTime[0]:0.00} s" : $"{Mathf.FloorToInt(_distance[0])} m  ·  {_time:0.0} s";
                _speed.text = $"{_meters[0].Speed * 3.6f:0} km/h";
            }
        }

        static void Dot(Image dot, float distance, float size, float height)
        {
            UiKit.Place(dot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, Mathf.Lerp(18f, height - 18f, distance / Length)), new Vector2(size, size));
        }

        protected override string ResultText(bool record, int best)
        {
            float time = PlayerPrefs.GetFloat(RecordKey, 0f);
            if (!_finished[0]) return $"{Mathf.FloorToInt(_distance[0])} m|Rekord: {(time > 0f ? $"{time:0.00} s" : "-")}";
            return $"{_finishTime[0]:0.00} s|{(record ? "NOVI REKORD!" : $"Rekord: {time:0.00} s")}";
        }

        /// <summary>The first over the line; if nobody finished, the one who ran further.</summary>
        protected override int Winner()
        {
            if (_firstOver >= 0) return _firstOver;
            if (Mathf.Abs(_distance[0] - _distance[1]) < 0.5f) return -1;
            return _distance[0] > _distance[1] ? 0 : 1;
        }

        protected override string TwoPlayerResult()
        {
            string Line(int p) => _finished[p] ? $"{_finishTime[p]:0.00} s" : $"{Mathf.FloorToInt(_distance[p])} m";
            int winner = Winner();
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: IGRAČ {winner + 1}!") + $"|Igrač 1: {Line(0)}   ·   Igrač 2: {Line(1)}";
        }

        // ---------- The simulated players: quick knee lifts, about five steps a second ----------

        Vector3? Leg(int side, float phase)
        {
            if (Current != Phase.Play) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI + phase);
            if (s < 0.2f) return null;
            float x = side == 0 ? 0.1f : -0.1f;
            return new Vector3(x, -0.45f, -0.9f);
        }

        Vector3? Arm(BodySpace body, int side, float phase)
        {
            if (Current != Phase.Play) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI + phase);
            float x = body.Shoulders.x + (side == 0 ? -0.25f : 0.25f);
            return new Vector3(x, body.Shoulders.y - 0.3f - s * 0.15f, 0.3f);
        }

        public Vector3? BotLeg(int side) => Leg(side, 0f);
        public Vector3? BotHand(int side) => Arm(Body, side, 0f);
        public float? BotStep() => null;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                // The second runner a little slower, so a winner is decided.
                float phase = p * 0.7f;
                BotDriver.Drive(simulators[p], side => Arm(body, side, phase), null, 0f, side => Leg(side, phase));
            }
        }

        public bool TestPassed(out string summary)
        {
            string One(int p) => _finished[p] ? $"player {p + 1} finished 100 m in {_finishTime[p]:0.00} s, {_meters[p].Steps} steps" : $"player {p + 1} ran {_distance[p]:0} m in {_time:0.0} s, {_meters[p].Steps} steps";
            summary = PlayerCount > 1 ? $"{One(0)}; {One(1)}; winner {Winner() + 1}" : One(0);
            bool ok = _finished[0] && _finishTime[0] < 25f;
            if (PlayerCount > 1) ok &= _finished[1] && _finishTime[1] < 25f;
            return ok;
        }
    }
}
