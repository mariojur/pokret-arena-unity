using System.Collections.Generic;
using System.Linq;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Staza s preprekama: run on the spot along a three-lane course. Low hurdles are jumped, bars across the course
    /// are ducked under, and walls block one or two lanes, so the player steps left or right to a free lane. Coins
    /// in the lanes are a bonus. 150 metres against the clock; every obstacle hit slows the runner down. For two,
    /// each player has their own course beside the other's, with the same obstacles: a straight race.
    /// </summary>
    public sealed class CourseGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        const float Length = 150f, LaneWidth = 0.75f, JumpRise = 0.07f, DuckDrop = 0.22f, Window = 1.4f, StepAside = 0.25f;
        const string RecordKey = "course.seconds";

        enum Kind { Hurdle, Bar, Wall, Coin }

        sealed class Obstacle
        {
            public Kind kind;
            public float z;
            public int lane;            // the lane for a coin; for a wall the lanes it blocks as bits
            public readonly Transform[] views = new Transform[2];
        }

        sealed class Racer
        {
            public readonly RunMeter meter = new RunMeter();
            public float distance, speed, time, stumble, home, standHead = 1.62f, laneCentre, flight = -1f;
            public int next, cleared, hit, coins, lane = 1;
            public bool finished;
            public readonly HashSet<Obstacle> taken = new HashSet<Obstacle>();
        }

        protected override bool ScoreRival => true;
        protected override string Title => "STAZA S PREPREKAMA";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override string HowTo =>
            "Trči na mjestu. Preskoči niske prepone, sagni se ispod šipki,\na zid zaobiđi korakom lijevo ili desno. Skupljaj novčiće!\n150 metara, što brže.";
        protected override Color Accent => Look.Orange;
        protected override float RoundSeconds => 75f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Park);

        readonly Racer[] _racers = { new Racer(), new Racer() };
        readonly List<Obstacle> _course = new List<Obstacle>();
        readonly Transform[] _tracks = new Transform[2];
        Transform _world;
        Material _hurdle, _bar, _wall, _coin, _ground, _line;
        float _follow, _overWait;
        bool _over;
        Text _info;

        float TrackX(int p) => PlayerCount > 1 ? (p == 0 ? -1.4f : 1.4f) : 0f;
        static float LaneX(int lane) => (lane - 1) * LaneWidth;

        protected override void Build()
        {
            _world = Stage.transform;
            _hurdle = Outdoor.Paint(new Color(0.95f, 0.55f, 0.15f), 0.4f);
            _bar = Outdoor.Paint(new Color(0.2f, 0.55f, 0.95f), 0.5f);
            _wall = Outdoor.Paint(new Color(0.85f, 0.3f, 0.3f), 0.35f);
            _coin = Outdoor.Paint(new Color(1f, 0.8f, 0.2f), 0.8f, true);
            _ground = Outdoor.Paint(new Color(0.78f, 0.6f, 0.42f), 0.15f);
            _line = Outdoor.Paint(Color.white, 0.3f);
            var pill = Look.HudPill(ScreenRoot, "Info", 26f);
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(980f, 60f));
            _info = Look.Text(pill.transform, "", 28, Color.white);
            UiKit.Fill(_info.rectTransform);
        }

        protected override void OnPlayersChosen()
        {
            MakeCourse();
            if (PlayerCount > 1) PlaceCamera(new Vector3(0f, 2.6f, -4.6f), new Vector3(0f, 1f, 7f));
            else PlaceCamera(new Vector3(0f, 2.2f, -3.8f), new Vector3(0f, 1f, 7f));
        }

        /// <summary>The same course for both players: obstacles every few metres, harder towards the end.</summary>
        void MakeCourse()
        {
            foreach (var o in _course)
                foreach (var v in o.views)
                    if (v != null) Destroy(v.gameObject);
            _course.Clear();
            foreach (var t in _tracks)
                if (t != null) Destroy(t.gameObject);
            var random = new System.Random(Random.Range(0, 100000));
            float z = 12f;
            var kinds = new[] { Kind.Hurdle, Kind.Bar, Kind.Wall };
            while (z < Length - 8f)
            {
                var kind = kinds[random.Next(kinds.Length)];
                var o = new Obstacle { kind = kind, z = z };
                if (kind == Kind.Wall)
                {
                    int free = random.Next(3);
                    o.lane = 7 & ~(1 << free);
                    if (random.NextDouble() < 0.4) o.lane = 1 << ((free + 1 + random.Next(2)) % 3);
                }
                _course.Add(o);
                // A few coins after it.
                int coinLane = random.Next(3);
                for (int c = 0; c < 3; c++) _course.Add(new Obstacle { kind = Kind.Coin, z = z + 3f + c * 1.2f, lane = coinLane });
                z += Mathf.Lerp(11f, 7.5f, z / Length) + (float)random.NextDouble() * 2f;
            }
            for (int p = 0; p < PlayerCount; p++)
            {
                var track = new GameObject("Track " + (p + 1)).transform;
                track.SetParent(_world, false);
                track.localPosition = new Vector3(TrackX(p), 0f, 0f);
                _tracks[p] = track;
                Outdoor.Solid("Ground", Neon.Cube, _ground, track, new Vector3(0f, 0.005f, Length * 0.5f), new Vector3(LaneWidth * 3f + 0.1f, 0.01f, Length + 10f), null, false);
                foreach (float x in new[] { -LaneWidth * 0.5f, LaneWidth * 0.5f })
                    Outdoor.Solid("Lane Line", Neon.Cube, _line, track, new Vector3(x, 0.012f, Length * 0.5f), new Vector3(0.03f, 0.005f, Length + 10f), null, false);
                Outdoor.Solid("Finish", Neon.Cube, _line, track, new Vector3(0f, 0.013f, Length), new Vector3(LaneWidth * 3f, 0.006f, 0.3f), null, false);
                foreach (var o in _course) o.views[p] = View(o, track);
            }
        }

        Transform View(Obstacle o, Transform track)
        {
            var root = new GameObject(o.kind.ToString()).transform;
            root.SetParent(track, false);
            root.localPosition = new Vector3(0f, 0f, o.z);
            float w = LaneWidth * 3f;
            switch (o.kind)
            {
                case Kind.Hurdle:
                    Outdoor.Solid("Bar", Neon.Cube, _hurdle, root, new Vector3(0f, 0.42f, 0f), new Vector3(w, 0.1f, 0.06f));
                    foreach (float x in new[] { -w * 0.5f, w * 0.5f })
                        Outdoor.Solid("Leg", Neon.Cube, _line, root, new Vector3(x, 0.21f, 0f), new Vector3(0.05f, 0.42f, 0.05f));
                    break;
                case Kind.Bar:
                    // A padded bar at chest height on two tall posts.
                    Outdoor.Solid("Bar", Neon.Cylinder, _bar, root, new Vector3(0f, 1.25f, 0f), new Vector3(0.16f, w * 0.5f + 0.1f, 0.16f), Quaternion.Euler(0f, 0f, 90f));
                    foreach (float x in new[] { -w * 0.5f - 0.1f, w * 0.5f + 0.1f })
                        Outdoor.Solid("Post", Neon.Cube, _line, root, new Vector3(x, 0.8f, 0f), new Vector3(0.08f, 1.6f, 0.08f));
                    break;
                case Kind.Wall:
                    for (int lane = 0; lane < 3; lane++)
                        if ((o.lane & (1 << lane)) != 0)
                            Outdoor.Solid("Wall", Neon.Cube, _wall, root, new Vector3(LaneX(lane), 0.9f, 0f), new Vector3(LaneWidth - 0.06f, 1.8f, 0.3f));
                    break;
                default:
                    Outdoor.Solid("Coin", Neon.Cylinder, _coin, root, new Vector3(LaneX(o.lane), 1f, 0f), new Vector3(0.3f, 0.025f, 0.3f), Quaternion.Euler(90f, 0f, 0f));
                    break;
            }
            return root;
        }

        protected override void OnRoundStart()
        {
            if (_tracks[0] == null || PlayerCount > 1 && _tracks[1] == null) OnPlayersChosen();
            for (int p = 0; p < 2; p++)
            {
                var r = _racers[p];
                r.meter.Reset();
                r.distance = r.speed = r.time = r.stumble = 0f;
                r.flight = -1f;
                r.next = r.cleared = r.hit = r.coins = 0;
                r.lane = 1;
                r.finished = false;
                r.taken.Clear();
                var body = BodyOf(p);
                if (body != null && body.Visible)
                {
                    r.home = r.laneCentre = body.Hips.x;
                    r.standHead = Mathf.Clamp(body.Head.y, 1.35f, 1.95f);
                }
            }
            foreach (var o in _course)
                foreach (var v in o.views)
                    if (v != null) v.gameObject.SetActive(true);
            _over = false;
            ArcadeSfx.Crowd(0.25f);
        }

        protected override void OnPlay(float dt)
        {
            if (_over)
            {
                _overWait -= dt;
                Place(dt);
                if (_overWait <= 0f) FinishRound();
                return;
            }
            bool all = true;
            for (int p = 0; p < PlayerCount; p++)
            {
                Move(p, dt);
                all &= _racers[p].finished;
            }
            Place(dt);
            Info();
            if (all)
            {
                _over = true;
                _overWait = 1.5f;
            }
        }

        void Move(int p, float dt)
        {
            var r = _racers[p];
            var body = BodyOf(p);
            if (r.finished) return;
            r.time += dt;
            r.meter.Update(body, dt, Prefs.Pace);
            float target = r.meter.Speed;
            if (r.stumble > 0f)
            {
                r.stumble -= dt;
                target *= 0.4f;
            }
            r.speed = Mathf.MoveTowards(r.speed, target, dt * 8f);
            r.distance += r.speed * dt;
            if (r.flight >= 0f && (r.flight += dt) > 0.5f) r.flight = -1f;
            if (body.Visible)
            {
                // The lane from where the player stands against their home spot.
                float x = body.Hips.x - r.home;
                if (x < -StepAside) r.lane = 0;
                else if (x > StepAside) r.lane = 2;
                else if (Mathf.Abs(x) < StepAside * 0.6f) r.lane = 1;
                if (body.Rise > JumpRise && r.flight < 0f) r.flight = 0f;
            }
            bool ducking = body.Visible && body.Head.y < r.standHead - DuckDrop;
            var color = PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow;
            Vector3 popup = new Vector3(TrackX(p), 2f, 3f);
            foreach (var o in _course)
            {
                if (r.taken.Contains(o)) continue;
                if (o.kind == Kind.Coin)
                {
                    if (Mathf.Abs(r.distance - o.z) < 0.6f && r.lane == o.lane)
                    {
                        r.taken.Add(o);
                        r.coins++;
                        o.views[p].gameObject.SetActive(false);
                        AddScore(p, 10, popup, Look.Yellow, null);
                        ArcadeSfx.Play(ArcadeSfx.Pop, 0.5f, 1.8f);
                    }
                    else if (r.distance > o.z + 0.6f) r.taken.Add(o);
                    continue;
                }
                if (r.distance < o.z - 0.2f) break;
                // At the obstacle: is the player doing the right thing?
                r.taken.Add(o);
                bool clear = o.kind == Kind.Hurdle ? r.flight >= 0f || body.Rise > JumpRise
                    : o.kind == Kind.Bar ? ducking
                    : (o.lane & (1 << r.lane)) == 0;
                if (clear)
                {
                    r.cleared++;
                    AddCombo(p);
                    int points = 20 + 5 * Mathf.Min(ComboOf(p), 6);
                    string call = o.kind == Kind.Hurdle ? "SKOK!" : o.kind == Kind.Bar ? "ISPOD!" : "ZAOBIĐENO!";
                    AddScore(p, points, popup, color, $"{call} +{points}");
                    ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.5f, 1.2f);
                }
                else
                {
                    r.hit++;
                    r.stumble = 0.9f;
                    BreakCombo(p);
                    AddScore(p, -15, popup, Look.Coral, PlayerCount > 1 ? $"{NameOf(p)}: AU! -15" : "AU! -15");
                    ArcadeSfx.Play(ArcadeSfx.Thud, 0.8f);
                    Shake(0.03f);
                }
                FileLog.Write($"[Course] P{p + 1} {o.kind} at {o.z:0} m: {(clear ? "clear" : "hit")} (lane {r.lane}, rise {body.Rise:0.00}, head drop {r.standHead - body.Head.y:0.00})");
            }
            if (r.distance >= Length)
            {
                r.finished = true;
                r.distance = Length;
                bool first = PlayerCount > 1 && !_racers[1 - p].finished;
                int points = Mathf.Max(0, Mathf.RoundToInt((60f - r.time) * 10f)) + (first ? 150 : 0);
                AddScore(p, points, popup + Vector3.up * 0.4f, color, $"CILJ! {r.time:0.0} s");
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.7f);
                if (PlayerCount < 2)
                {
                    float best = PlayerPrefs.GetFloat(RecordKey, 0f);
                    if (best <= 0f || r.time < best) PlayerPrefs.SetFloat(RecordKey, r.time);
                }
                FileLog.Write($"[Course] P{p + 1} finished in {r.time:0.0} s, cleared {r.cleared}, hit {r.hit}, coins {r.coins}");
            }
        }

        void Place(float dt)
        {
            float follow = PlayerCount > 1 ? Mathf.Min(_racers[0].distance, _racers[1].distance) : _racers[0].distance;
            _follow = Mathf.Lerp(_follow, follow, 1f - Mathf.Exp(-dt / 0.2f));
            _world.position = new Vector3(0f, 0f, -_follow);
            for (int p = 0; p < PlayerCount; p++)
            {
                var r = _racers[p];
                var avatar = AvatarOf(p);
                var body = BodyOf(p);
                if (avatar == null || body == null) continue;
                // The character runs in its lane: the step aside shows as a whole lane.
                float wanted = TrackX(p) + LaneX(r.lane);
                r.laneCentre = Mathf.Lerp(r.laneCentre, wanted - (body.Hips.x - r.home), 1f - Mathf.Exp(-dt / 0.12f));
                float y = r.flight >= 0f ? Mathf.Sin(r.flight / 0.5f * Mathf.PI) * 0.35f : 0f;
                avatar.offset = new Vector3(r.laneCentre - r.home, y, r.distance - _follow);
            }
            foreach (var o in _course)
                if (o.kind == Kind.Coin)
                    foreach (var v in o.views)
                        if (v != null) v.localRotation = Quaternion.Euler(0f, Time.time * 180f, 0f);
        }

        void Info()
        {
            string Line(int p) => $"{(PlayerCount > 1 ? NameOf(p) + ": " : "")}{_racers[p].distance:0}/{Length:0} m · novčići {_racers[p].coins}";
            _info.text = PlayerCount > 1 ? $"{Line(0)}     {Line(1)}" : $"{Line(0)} · {_racers[0].time:0.0} s";
        }

        protected override int Winner()
        {
            var a = _racers[0];
            var b = _racers[1];
            if (a.finished != b.finished) return a.finished ? 0 : 1;
            if (!a.finished) return a.distance > b.distance + 0.5f ? 0 : b.distance > a.distance + 0.5f ? 1 : -1;
            return Mathf.Abs(a.time - b.time) < 0.01f ? -1 : a.time < b.time ? 0 : 1;
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            string Line(int p) => $"{NameOf(p)}: {(_racers[p].finished ? $"{_racers[p].time:0.0} s" : $"{_racers[p].distance:0} m")} · udaraca {_racers[p].hit} · novčića {_racers[p].coins}";
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{Line(0)}\n{Line(1)}";
        }

        protected override string ResultText(bool record, int best)
        {
            var r = _racers[0];
            float top = PlayerPrefs.GetFloat(RecordKey, 0f);
            return $"{(r.finished ? $"{r.time:0.0} s" : $"{r.distance:0} m")}|prepreka {r.cleared}, udaraca {r.hit}, novčića {r.coins} · rekord {(top > 0f ? $"{top:0.0} s" : "–")}";
        }

        // ---------- The simulated players: run; jump, duck or step at each obstacle ----------

        Obstacle Ahead(int p)
        {
            var r = _racers[p];
            foreach (var o in _course)
                if (o.kind != Kind.Coin && o.z > r.distance - 0.1f) return o;
            return null;
        }

        int SafeLane(Obstacle o)
        {
            for (int lane = 1, i = 0; i < 3; i++, lane = (lane + 1) % 3)
                if ((o.lane & (1 << lane)) == 0) return lane;
            return 1;
        }

        bool Near(int p, Obstacle o, float before) => o != null && o.z - _racers[p].distance < before && o.z - _racers[p].distance > -0.3f;

        Vector3? Leg(int p, int side)
        {
            if (Current != Phase.Play || _racers[p].finished) return null;
            var o = Ahead(p);
            if (Near(p, o, 1.2f) && o.kind != Kind.Wall) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * (4.8f - p * 0.4f) + side * Mathf.PI);
            return s < 0.2f ? (Vector3?)null : new Vector3(side == 0 ? 0.1f : -0.1f, -0.45f, -0.9f);
        }

        Vector3? Arm(BodySpace body, int side)
        {
            if (Current != Phase.Play) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            return new Vector3(body.Shoulders.x + (side == 0 ? -0.25f : 0.25f), body.Shoulders.y - 0.3f - s * 0.15f, 0.3f);
        }

        float Lift(int p)
        {
            if (Current != Phase.Play) return 0f;
            var o = Ahead(p);
            if (o == null) return 0f;
            if (o.kind == Kind.Hurdle && Near(p, o, 1.2f)) return 0.35f;
            if (o.kind == Kind.Bar && Near(p, o, 3f)) return -0.5f;
            return 0f;
        }

        float? Step(int p)
        {
            if (Current != Phase.Play) return null;
            var r = _racers[p];
            var o = Ahead(p);
            int lane = o != null && o.kind == Kind.Wall && o.z - r.distance < 6f ? SafeLane(o) : 1;
            return r.home + (lane - 1) * 0.45f;
        }

        public Vector3? BotLeg(int side) => Leg(0, side);
        public Vector3? BotHand(int side) => Arm(Body, side);
        public float? BotStep() => Step(0);
        public float BotLift() => Lift(0);

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                int player = p;
                BotDriver.Drive(simulators[p], side => Arm(body, side), Step(player), Lift(player), side => Leg(player, side));
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: " + string.Join("; ", Enumerable.Range(0, PlayerCount).Select(p =>
                $"P{p + 1} {(_racers[p].finished ? $"{_racers[p].time:0.0} s" : $"{_racers[p].distance:0} m")}, cleared {_racers[p].cleared}, hit {_racers[p].hit}, coins {_racers[p].coins}"));
            bool ok = true;
            for (int p = 0; p < PlayerCount; p++) ok &= _racers[p].distance > 60f && _racers[p].cleared >= 4 && _racers[p].cleared > _racers[p].hit;
            return ok;
        }
    }
}
