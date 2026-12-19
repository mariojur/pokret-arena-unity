using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Sprint 100 m: the player runs on the spot, lifting the knees, and the faster the steps, the faster their
    /// runner goes down the red track in the stadium. A see-through rival runs in the next lane at the pace of
    /// the player's record (or a steady pace the first time). The time decides the points.
    /// </summary>
    public sealed class SprintGame : ArcadeGame, IBotGame, IBotLegs
    {
        const float Length = 100f, Lane = 1.6f, Limit = 45f;
        const string RecordKey = "sprint.time";

        protected override string Title => "SPRINT 100 M";
        protected override string HowTo =>
            "Trči na mjestu što brže možeš!\nPodiži koljena visoko – što brži koraci, to brže trčiš.\nPobijedi prozirnog suparnika.";
        protected override Color Accent => Look.Coral;
        protected override float RoundSeconds => Limit;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Track);
        protected override Color[] HandColors => new[] { Look.Coral, Look.Coral };

        readonly RunMeter _meter = new RunMeter();
        Transform _world;
        Runner _rival;
        float _distance, _rivalDistance, _rivalSpeed, _time, _finishTime, _endAt = float.MaxValue;
        bool _finished, _rivalFinished;
        Image _bar, _youDot, _rivalDot;
        Text _metres, _speed;
        Transform[] _chevrons;

        public int Steps => _meter.Steps;
        public float FinishTime => _finished ? _finishTime : 0f;

        protected override void Build()
        {
            Avatar.shirtColor = Look.Coral;
            // The stadium moves past the player, who stays in front of the camera in the middle of a lane.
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
            // Chevrons painted on the player's lane, which run past and show the speed.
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

            // A tall progress bar on the right with the player and the rival.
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
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(360f, 60f));
            _metres = Look.Text(pill.transform, "", 34, Color.white);
            UiKit.Fill(_metres.rectTransform);
            var speedPill = Look.HudPill(ScreenRoot, "Speed", 26f);
            UiKit.Place(speedPill.rectTransform, new Vector2(0f, 0f), new Vector2(170f, 60f), new Vector2(240f, 60f));
            _speed = Look.Text(speedPill.transform, "", 30, Color.white);
            UiKit.Fill(_speed.rectTransform);
            PlaceCamera(new Vector3(0f, 2.1f, -4.2f), new Vector3(0f, 1.1f, 6f));
        }

        protected override void OnRoundStart()
        {
            _meter.Reset();
            _distance = _rivalDistance = _time = _finishTime = 0f;
            _endAt = float.MaxValue;
            _finished = _rivalFinished = false;
            float record = PlayerPrefs.GetFloat(RecordKey, 0f);
            // The rival runs the record time, or a steady 16 seconds (easier or harder with the setting).
            _rivalSpeed = Length / (record > 0f ? record : 16f / Prefs.Pace);
            Place();
        }

        protected override void OnAnyFrame(float dt)
        {
            if (Current != Phase.Play) _rival.Run(0f, dt);
        }

        protected override void OnPlay(float dt)
        {
            _time += dt;
            _meter.Update(Body, dt);
            if (!_finished)
            {
                _distance += _meter.Speed * dt;
                if (_meter.Stepped) ArcadeSfx.Play(ArcadeSfx.Thud, 0.12f, Random.Range(1.5f, 1.8f));
                if (_distance >= Length)
                {
                    _distance = Length;
                    _finished = true;
                    _finishTime = _time;
                    bool won = !_rivalFinished;
                    int points = Mathf.Max(100, Mathf.RoundToInt((30f - _finishTime) * 100f)) + (won ? 300 : 0);
                    AddScore(points, new Vector3(0f, 2.2f, 2f), Look.Yellow, won ? "POBJEDA! +300" : null);
                    ShowBanner($"{_finishTime:0.00} s", Look.Orange, 2f);
                    ArcadeSfx.Play(ArcadeSfx.Combo, 0.8f);
                    Sparks.Burst(new Vector3(0f, 2f, 2f), Look.Yellow, 60, 4f, 0.08f);
                    float record = PlayerPrefs.GetFloat(RecordKey, 0f);
                    if (record <= 0f || _finishTime < record) PlayerPrefs.SetFloat(RecordKey, _finishTime);
                    _endAt = _time + 2.5f;
                }
            }
            else
            {
                _meter.Update(null, dt);
                if (_time >= _endAt) { _endAt = float.MaxValue; FinishRound(); }
            }

            if (!_rivalFinished)
            {
                _rivalDistance += _rivalSpeed * dt;
                if (_rivalDistance >= Length) { _rivalDistance = Length; _rivalFinished = true; }
            }
            _rival.Run(_rivalFinished ? 0f : _rivalSpeed, dt);
            Place();
        }

        void Place()
        {
            // The player's lane centre is at x = 0, so the world sits half a lane to the side.
            _world.position = new Vector3(Lane * 0.5f, 0f, -_distance);
            _rival.transform.position = new Vector3(Lane, 0f, _rivalDistance - _distance);
            for (int i = 0; i < _chevrons.Length; i++)
            {
                float z = Mathf.Repeat(i * 3f - _distance, _chevrons.Length * 3f) - 4f;
                _chevrons[i].position = new Vector3(0f, 0f, z);
                _chevrons[i].gameObject.SetActive(_distance + z < Length - 1f);
            }
            float height = ((RectTransform)_bar.transform.parent).rect.height;
            _bar.rectTransform.sizeDelta = new Vector2(0f, Mathf.Max(36f, height * _distance / Length));
            Dot(_youDot, _distance, 44f, height);
            Dot(_rivalDot, _rivalDistance, 30f, height);
            _metres.text = _finished ? $"CILJ! {_finishTime:0.00} s" : $"{Mathf.FloorToInt(_distance)} m  ·  {_time:0.0} s";
            _speed.text = $"{_meter.Speed * 3.6f:0} km/h";
        }

        static void Dot(Image dot, float distance, float size, float height)
        {
            UiKit.Place(dot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, Mathf.Lerp(18f, height - 18f, distance / Length)), new Vector2(size, size));
        }

        protected override string ResultText(bool record, int best)
        {
            float time = PlayerPrefs.GetFloat(RecordKey, 0f);
            if (!_finished) return $"{Mathf.FloorToInt(_distance)} m|Rekord: {(time > 0f ? $"{time:0.00} s" : "-")}";
            return $"{_finishTime:0.00} s|{(record ? "NOVI REKORD!" : $"Rekord: {time:0.00} s")}";
        }

        // ---------- The simulated player: quick knee lifts, about five steps a second ----------

        public Vector3? BotLeg(int side)
        {
            if (Current != Phase.Play) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            if (s < 0.2f) return null;
            float x = side == 0 ? 0.1f : -0.1f;
            return new Vector3(x, -0.45f, -0.9f);
        }

        public Vector3? BotHand(int side)
        {
            if (Current != Phase.Play) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            float x = Body.Shoulders.x + (side == 0 ? -0.25f : 0.25f);
            return new Vector3(x, Body.Shoulders.y - 0.3f - s * 0.15f, 0.3f);
        }

        public float? BotStep() => null;
        public float BotLift() => 0f;

        public bool TestPassed(out string summary)
        {
            summary = _finished ? $"finished 100 m in {_finishTime:0.00} s, {_meter.Steps} steps" : $"ran {_distance:0} m in {_time:0.0} s, {_meter.Steps} steps";
            return _finished && _finishTime < 25f;
        }
    }
}
