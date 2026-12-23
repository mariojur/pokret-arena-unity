using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Sprint 100 m: the players run on the spot, lifting the knees, and the faster the steps, the faster their
    /// runner goes down the red track in the stadium. Each runner is a real 3D person copying their player.
    /// Three races: two heats and a final. Each starts like a real one: "na mjesta", "pozor" and the gun after a
    /// wait nobody can guess; running before the gun is a false start (a horn, points off, the start again).
    /// A close finish is a photo finish. One player races a see-through rival (faster each race, the final at the
    /// record pace); two players race each other in neighbouring lanes, and the final decides the winner.
    /// </summary>
    public sealed class SprintGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        const float Length = 100f, Lane = 1.6f, Limit = 150f, PhotoGap = 0.15f, TopSpeed = 11f;
        const int Heats = 3;
        const string RecordKey = "sprint.time";
        static readonly string[] HeatNames = { "UTRKA 1", "UTRKA 2", "FINALE" };

        enum Step { Marks, Set, Run, After }

        protected override string Title => "SPRINT 100 M";
        protected override string HowTo =>
            "Tri utrke: dvije kvalifikacije i FINALE.\nNa \"POZOR\" stoj mirno, trči tek na pucanj!\nPodiži koljena visoko – što brži koraci, to brže trčiš.\nSam: pobijedi suparnika. Dvoje: finale odlučuje.";
        protected override Color Accent => Look.Coral;
        protected override float RoundSeconds => Limit;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Track);
        protected override Color[] HandColors => new[] { Look.Coral, Look.Coral };
        protected override bool TwoPlayers => true;

        readonly RunMeter[] _meters = { new RunMeter(), new RunMeter() };
        readonly float[] _distance = new float[2], _finishTime = new float[2], _laneCentre = new float[2];
        readonly bool[] _finished = new bool[2];
        // Per race and player: the time (0: did not finish) and the place.
        readonly float[,] _heatTimes = new float[Heats, 2];
        readonly int[] _heatWins = new int[2], _falseStarts = new int[2], _heatFalse = new int[2];
        /// <summary>Out of this race: a second false start in the same race (research 23.12.; real athletics is stricter).</summary>
        readonly bool[] _out = new bool[2];
        const int FalseStartsAllowed = 1;
        Transform _world;
        Runner _rival;
        float _rivalDistance, _rivalSpeed, _rivalTime, _time, _follow, _stageAt, _gunAt;
        bool _rivalFinished, _photo;
        int _firstOver = -1, _heat, _finalWinner = -1, _rivalWins;
        Step _stage;
        Image _bar, _youDot, _rivalDot, _gauge;
        Text _metres, _speed;
        Transform[] _chevrons;
        float _best;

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
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(760f, 60f));
            _metres = Look.Text(pill.transform, "", 34, Color.white);
            UiKit.Fill(_metres.rectTransform);
            _metres.supportRichText = true;
            // The live speed: a big number and a gauge filling up to top speed.
            var speedPill = Look.HudPill(ScreenRoot, "Speed", 26f);
            UiKit.Place(speedPill.rectTransform, new Vector2(0f, 0f), new Vector2(200f, 70f), new Vector2(340f, 96f));
            var track = Look.Image(speedPill.transform, "Gauge", Look.Round, new Color(1f, 1f, 1f, 0.18f), true);
            Look.Radius(track, 8f);
            UiKit.Place(track.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(300f, 16f));
            _gauge = Look.Image(track.transform, "Fill", Look.Round, Look.Coral, true);
            Look.Radius(_gauge, 8f);
            _gauge.rectTransform.anchorMin = Vector2.zero;
            _gauge.rectTransform.anchorMax = Vector2.one;
            _gauge.rectTransform.offsetMin = _gauge.rectTransform.offsetMax = Vector2.zero;
            _gauge.rectTransform.pivot = new Vector2(0f, 0.5f);
            _speed = Look.Text(speedPill.transform, "", 40, Color.white);
            UiKit.Place(_speed.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(330f, 56f));
            _speed.supportRichText = true;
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
            _heat = 0;
            _finalWinner = -1;
            _rivalWins = 0;
            _best = PlayerPrefs.GetFloat(RecordKey, 0f);
            for (int p = 0; p < 2; p++)
            {
                _heatWins[p] = _falseStarts[p] = 0;
                for (int h = 0; h < Heats; h++) _heatTimes[h, p] = 0f;
                var body = BodyOf(p);
                _laneCentre[p] = body != null && body.Visible ? body.Hips.x : LaneX(p);
            }
            _time = 0f;
            ArcadeSfx.Crowd(0.18f);
            StartHeat();
        }

        /// <summary>Back to the start line for the next race.</summary>
        void StartHeat()
        {
            for (int p = 0; p < 2; p++)
            {
                _meters[p].Reset();
                _distance[p] = _finishTime[p] = 0f;
                _finished[p] = false;
                _heatFalse[p] = 0;
                _out[p] = false;
            }
            _rivalDistance = _rivalTime = _follow = 0f;
            _rivalFinished = _photo = false;
            _firstOver = -1;
            // The rival gets faster: an easy first heat, then a little quicker, the final at the record pace.
            float record = _best > 0f ? _best : 16f / Prefs.Pace;
            float[] times = { record * 1.12f, record * 1.04f, record };
            _rivalSpeed = Length / times[_heat];
            Marks();
            Place(0f);
        }

        void Marks()
        {
            _stage = Step.Marks;
            _stageAt = _time;
            ShowBanner($"{HeatNames[_heat]}\n<size=48>NA MJESTA…</size>", Look.Orange, 1.3f);
            ArcadeSfx.Play(ArcadeSfx.Sting, 0.4f);
            FileLog.Write($"[Sprint] {HeatNames[_heat]}: on your marks");
        }

        protected override void OnAnyFrame(float dt)
        {
            if (Current != Phase.Play) _rival.Run(0f, dt);
            if (Current != Phase.Play) Place(dt);
        }

        protected override void OnPlay(float dt)
        {
            _time += dt;
            switch (_stage)
            {
                case Step.Marks:
                    for (int p = 0; p < PlayerCount; p++) _meters[p].Update(BodyOf(p), dt);
                    if (_time - _stageAt > 1.3f)
                    {
                        _stage = Step.Set;
                        _stageAt = _time;
                        // The gun comes after a wait nobody can guess.
                        _gunAt = _time + Random.Range(1.2f, 2.4f);
                        for (int p = 0; p < 2; p++) _meters[p].Reset();
                        ShowBanner("POZOR…", Look.Orange, 3f);
                    }
                    break;
                case Step.Set:
                    for (int p = 0; p < PlayerCount; p++)
                    {
                        if (_out[p]) continue;
                        _meters[p].Update(BodyOf(p), dt);
                        // Two steps before the gun is a false start (one could be a wobble).
                        if (_meters[p].Steps >= 2) { FalseStart(p); return; }
                    }
                    if (_time >= _gunAt)
                    {
                        _stage = Step.Run;
                        _stageAt = _time;
                        for (int p = 0; p < 2; p++) _meters[p].Reset();
                        ArcadeSfx.Play(ArcadeSfx.Gun, 1f);
                        ArcadeSfx.Play(ArcadeSfx.Cheer, 0.5f);
                        ShowBanner("KRENI!", Look.Green, 0.7f);
                        FlashScreen(Color.white, 0.25f);
                    }
                    break;
                case Step.Run:
                    Race(dt);
                    break;
                case Step.After:
                    for (int p = 0; p < PlayerCount; p++) _meters[p].Update(null, dt);
                    if (_time - _stageAt > 2.8f)
                    {
                        if (_heat < Heats - 1) { _heat++; StartHeat(); }
                        else FinishRound();
                    }
                    break;
            }
            _rival.Run(_stage == Step.Run && !_rivalFinished && PlayerCount < 2 ? _rivalSpeed : 0f, dt);
            Place(dt);
        }

        void FalseStart(int p)
        {
            _falseStarts[p]++;
            _heatFalse[p]++;
            AddScore(p, -50, new Vector3(LaneX(p), 2.2f, 2f), Look.Coral, PlayerCount > 1 ? $"{NameOf(p)}: LAŽNI START! -50" : "LAŽNI START! -50");
            if (_heatFalse[p] > FalseStartsAllowed)
            {
                _out[p] = true;
                ShowBanner(PlayerCount > 1 ? $"DRUGI LAŽNI START!\n<size=48>{NameOf(p)} je izvan ove utrke</size>" : "DRUGI LAŽNI START!\n<size=48>izvan si ove utrke</size>", Look.Coral, 2f);
            }
            else
                ShowBanner(PlayerCount > 1 ? $"LAŽNI START! (opomena)\n<size=48>{NameOf(p)} – još jedan i ispadaš</size>" : "LAŽNI START! (opomena)\n<size=48>još jedan i ispadaš iz utrke</size>", Look.Coral, 1.6f);
            ArcadeSfx.Play(ArcadeSfx.Horn, 0.9f);
            FileLog.Write($"[Sprint] {HeatNames[_heat]}: false start by player {p + 1}");
            for (int q = 0; q < 2; q++) _meters[q].Reset();
            Marks();
        }

        void Race(float dt)
        {
            float raceTime = _time - _stageAt;
            for (int p = 0; p < PlayerCount; p++) RunPlayer(p, dt, raceTime);
            if (PlayerCount < 2 && !_rivalFinished)
            {
                _rivalDistance += _rivalSpeed * dt;
                if (_rivalDistance >= Length)
                {
                    _rivalDistance = Length;
                    _rivalFinished = true;
                    _rivalTime = raceTime;
                    if (_finished[0]) PhotoFinish(raceTime - _finishTime[0]);
                }
            }
            bool allDone = true;
            bool anyIn = false;
            for (int p = 0; p < PlayerCount; p++) { allDone &= _finished[p] || _out[p]; anyIn |= !_out[p]; }
            // Everyone out: alone, the rival still runs the race; two players out ends it at once.
            if (!anyIn && PlayerCount < 2) allDone = _rivalFinished;
            // The race ends when all are over the line, 10 s after the first, or after 40 s.
            bool firstLong = _firstOver >= 0 && raceTime - _finishTime[_firstOver] > 10f;
            if (allDone || firstLong || raceTime > 40f) EndHeat(raceTime);
        }

        void RunPlayer(int p, float dt, float raceTime)
        {
            var meter = _meters[p];
            if (_finished[p] || _out[p])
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
            _finishTime[p] = raceTime;
            _heatTimes[_heat, p] = raceTime;
            bool first = _firstOver < 0;
            if (first) _firstOver = p;
            else PhotoFinish(raceTime - _finishTime[_firstOver]);
            // Alone: a photo finish against the rival too.
            if (PlayerCount < 2 && _rivalFinished) PhotoFinish(raceTime - _rivalTime);
            bool won = PlayerCount > 1 ? first : !_rivalFinished;
            bool final = _heat == Heats - 1;
            if (won) _heatWins[p]++;
            int points = Mathf.Max(100, Mathf.RoundToInt((30f - raceTime) * 100f)) + (won ? (final ? 600 : 300) : 0);
            Vector3 at = new Vector3(LaneX(p), 2.2f, 2f);
            string call = won ? (PlayerCount > 1 ? $"{NameOf(p)} PRVI! +{(final ? 600 : 300)}" : $"POBJEDA! +{(final ? 600 : 300)}") : null;
            AddScore(p, points, at, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, call);
            bool record = PlayerCount < 2 && (_best <= 0f || raceTime < _best);
            if (record)
            {
                _best = raceTime;
                PlayerPrefs.SetFloat(RecordKey, raceTime);
                PlayerPrefs.Save();
            }
            if (!_photo) ShowBanner(PlayerCount > 1 ? $"{NameOf(p)}: {raceTime:0.00} s" : record ? $"{raceTime:0.00} s · REKORD!" : $"{raceTime:0.00} s", record ? Look.Yellow : Look.Orange, 2f);
            ArcadeSfx.Play(ArcadeSfx.Combo, 0.8f);
            ArcadeSfx.Play(ArcadeSfx.Cheer, won ? 0.9f : 0.5f);
            Sparks.Burst(at, Look.Yellow, 60, 4f, 0.08f);
            // Only alone: slow time would help the player who is still running.
            if (PlayerCount == 1) SlowMotion.Play(0.6f, 0.45f);
            Replay.Mark(new Vector3(at.x, 0f, at.z), won ? "POBJEDA U CILJU" : "CILJ", won ? 3f : 1f);
            FileLog.Write($"[Sprint] {HeatNames[_heat]}: player {p + 1} finished in {raceTime:0.00} s with {meter.Steps} steps{(won ? ", first" : "")}{(record ? ", record" : "")}");
        }

        /// <summary>Two over the line almost together: the camera flashes and the gap is shown to the hundredth.</summary>
        void PhotoFinish(float gap)
        {
            if (gap > PhotoGap || _photo) return;
            _photo = true;
            FlashScreen(Color.white, 0.8f);
            ShowBanner($"FOTO-FINIŠ!\n<size=52>razlika {gap:0.00} s</size>", Look.Yellow, 2.2f);
            ArcadeSfx.Play(ArcadeSfx.Sting, 0.7f);
            FileLog.Write($"[Sprint] Photo finish: {gap:0.000} s");
        }

        void EndHeat(float raceTime)
        {
            _stage = Step.After;
            _stageAt = _time;
            if (PlayerCount < 2 && _rivalFinished && (!_finished[0] || _out[0] || _rivalTime < _finishTime[0])) _rivalWins++;
            if (_heat == Heats - 1) _finalWinner = PlayerCount > 1 ? Leader() : (_finished[0] && (!_rivalFinished || _finishTime[0] <= _rivalTime) ? 0 : 1);
            FileLog.Write($"[Sprint] {HeatNames[_heat]} over after {raceTime:0.0} s: distances {_distance[0]:0} / {_distance[1]:0} m, rival {_rivalDistance:0} m");
        }

        /// <summary>Of the two players in this race: the first over the line, or else the one further on.</summary>
        int Leader()
        {
            if (_firstOver >= 0) return _firstOver;
            if (Mathf.Abs(_distance[0] - _distance[1]) < 0.5f) return -1;
            return _distance[0] > _distance[1] ? 0 : 1;
        }

        void Place(float dt)
        {
            bool two = PlayerCount > 1 && Current != Phase.Ready;
            // The camera follows the runner behind, so both stay in sight; the stadium moves past.
            float follow = two ? Mathf.Min(_distance[0], _distance[1]) : _distance[0];
            _follow = dt <= 0f || follow < _follow - 5f ? follow : Mathf.Lerp(_follow, follow, 1f - Mathf.Exp(-dt / 0.2f));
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
            float raceTime = _stage == Step.Run ? _time - _stageAt : 0f;
            string heat = Current == Phase.Play ? HeatNames[_heat] + "  ·  " : "";
            if (two)
            {
                string Line(int p) => _finished[p] ? $"{_finishTime[p]:0.00} s" : $"{Mathf.FloorToInt(_distance[p])} m";
                _metres.text = $"{heat}<color=#{ColorUtility.ToHtmlStringRGB(PlayersView.Colors[0])}>{NameOf(0)}: {Line(0)}</color>   ·   <color=#{ColorUtility.ToHtmlStringRGB(PlayersView.Colors[1])}>{NameOf(1)}: {Line(1)}</color>";
                _speed.text = $"<color=#{ColorUtility.ToHtmlStringRGB(PlayersView.Colors[0])}>{_meters[0].Speed * 3.6f:0}</color> · <color=#{ColorUtility.ToHtmlStringRGB(PlayersView.Colors[1])}>{_meters[1].Speed * 3.6f:0}</color> km/h";
            }
            else
            {
                string record = _best > 0f ? $"  ·  rekord {_best:0.00}" : "";
                _metres.text = _finished[0] ? $"{heat}CILJ! {_finishTime[0]:0.00} s" : $"{heat}{Mathf.FloorToInt(_distance[0])} m  ·  {raceTime:0.0} s{record}";
                _speed.text = $"{_meters[0].Speed * 3.6f:0} km/h";
            }
            // The gauge: the faster player's speed, green near top speed.
            float fast = Mathf.Max(_meters[0].Speed, two ? _meters[1].Speed : 0f) / TopSpeed;
            _gauge.rectTransform.localScale = new Vector3(Mathf.Clamp01(fast), 1f, 1f);
            _gauge.color = Color.Lerp(Look.Coral, Look.Green, Mathf.Clamp01((fast - 0.5f) * 2f));
        }

        static void Dot(Image dot, float distance, float size, float height)
        {
            UiKit.Place(dot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, Mathf.Lerp(18f, height - 18f, distance / Length)), new Vector2(size, size));
        }

        protected override void OnRoundEnd()
        {
            ArcadeSfx.Crowd(0.08f);
            FileLog.Write($"[Sprint] Meeting over: {Times(0)}{(PlayerCount > 1 ? $" / {Times(1)}" : "")}, race wins {_heatWins[0]}:{(PlayerCount > 1 ? _heatWins[1] : _rivalWins)}, false starts {_falseStarts[0]}/{_falseStarts[1]}, final winner {_finalWinner + 1}");
        }

        string Times(int p)
        {
            var parts = new string[Heats];
            for (int h = 0; h < Heats; h++) parts[h] = _heatTimes[h, p] > 0f ? $"{_heatTimes[h, p]:0.00}" : "-";
            return string.Join(" · ", parts);
        }

        float BestTime(int p)
        {
            float best = 0f;
            for (int h = 0; h < Heats; h++) if (_heatTimes[h, p] > 0f && (best <= 0f || _heatTimes[h, p] < best)) best = _heatTimes[h, p];
            return best;
        }

        protected override string ResultText(bool record, int best)
        {
            float mine = BestTime(0);
            string top = mine > 0f ? $"{mine:0.00} s" : $"{Mathf.FloorToInt(_distance[0])} m";
            bool newRecord = mine > 0f && mine <= _best + 0.001f;
            string final = _finalWinner == 0 ? "finale DOBIVENO" : "finale izgubljeno";
            return $"{top}|Utrke: {Times(0)} s · {final} · pobjeda {_heatWins[0]}/{Heats}\n{(newRecord ? "NOVI REKORD!" : $"Rekord: {_best:0.00} s")}{(_falseStarts[0] > 0 ? $" · lažnih startova {_falseStarts[0]}" : "")}";
        }

        /// <summary>The final decides; if it was not run to the end, the most race wins.</summary>
        protected override int Winner()
        {
            if (_finalWinner >= 0) return _finalWinner;
            if (_heatWins[0] != _heatWins[1]) return _heatWins[0] > _heatWins[1] ? 0 : 1;
            return Leader();
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return (winner < 0 ? "NERIJEŠENO!" : $"{NameOf(winner)} POBJEĐUJE{(_finalWinner >= 0 ? " U FINALU" : "")}!") +
                $"|{NameOf(0)}: {Times(0)} s · pobjeda {_heatWins[0]}\n{NameOf(1)}: {Times(1)} s · pobjeda {_heatWins[1]}";
        }

        // ---------- The simulated players: quick knee lifts, about five steps a second ----------

        bool _botJumpedGun;

        Vector3? Leg(int side, float phase)
        {
            if (Current != Phase.Play) return null;
            // Stands still for the start; once (in the second race) it runs too early, to show a false start.
            bool early = _heat == 1 && _stage == Step.Set && !_botJumpedGun && _time - _stageAt > 0.5f;
            if (_stage != Step.Run && !early) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI + phase);
            if (s < 0.2f) return null;
            float x = side == 0 ? 0.1f : -0.1f;
            return new Vector3(x, -0.45f, -0.9f);
        }

        Vector3? Arm(BodySpace body, int side, float phase)
        {
            if (Current != Phase.Play || _stage != Step.Run) return null;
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
            if (_falseStarts[0] + _falseStarts[1] > 0) _botJumpedGun = true;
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
            summary = $"races {_heat + 1}/{Heats}: player 1 {Times(0)}{(PlayerCount > 1 ? $"; player 2 {Times(1)}" : $"; rival wins {_rivalWins}")}; race wins {_heatWins[0]}:{_heatWins[1]}, false starts {_falseStarts[0] + _falseStarts[1]}, winner {Winner() + 1}";
            bool ok = _heat == Heats - 1 && _stage == Step.After && _falseStarts[0] + _falseStarts[1] > 0;
            for (int p = 0; p < PlayerCount; p++)
                for (int h = 0; h < Heats; h++) ok &= _heatTimes[h, p] > 0f && _heatTimes[h, p] < 25f;
            return ok;
        }
    }
}
