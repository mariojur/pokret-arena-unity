using System.Linq;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Prepone: a 60 m race over six hurdles. Run on the spot to run; jump for real in front of each hurdle to clear
    /// it. A hurdle not jumped is knocked over: the runner stumbles and loses speed and points. Alone against a rival
    /// runner; for two, lane against lane, the faster time wins.
    /// </summary>
    public sealed class HurdlesGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        const float Length = 60f, Lane = 1.6f, First = 13f, Spacing = 8.5f, JumpRise = 0.07f, Before = 1.7f, After = 0.25f;
        const int Count = 6;
        const string RecordKey = "hurdles.seconds";

        sealed class Racer
        {
            public readonly RunMeter meter = new RunMeter();
            public float distance, speed, time, flight = -1f, stumble, laneCentre;
            public int next, cleared, knocked;
            public bool finished;
            public readonly Transform[] hurdles = new Transform[Count];
            public readonly bool[] down = new bool[Count];
        }

        protected override string Title => "PREPONE";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override string HowTo =>
            "Trči na mjestu, a ispred svake prepone SKOČI!\nPrepona koju ne preskočiš padne, a ti se spotakneš.\n60 metara, šest prepona: tko je brži?";
        protected override Color Accent => Look.Coral;
        protected override float RoundSeconds => 60f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Track);
        protected override Color[] HandColors => new[] { Look.Orange, Look.Orange };

        readonly Racer[] _racers = { new Racer(), new Racer() };
        readonly Racer _rival = new Racer();
        Runner _rivalBody;
        Transform _world;
        float _follow, _clock, _rivalSpeed, _overWait;
        bool _over;
        Text _info;

        float LaneX(int p) => PlayerCount > 1 ? (p == 0 ? -Lane * 0.5f : Lane * 0.5f) : 0f;
        static float HurdleAt(int i) => First + i * Spacing;

        protected override void Build()
        {
            _world = Stage.transform;
            var white = Outdoor.Paint(Color.white, 0.3f);
            var lines = new GameObject("Race Lines").transform;
            lines.SetParent(_world, false);
            Outdoor.Solid("Start", Neon.Cube, white, lines, new Vector3(0f, 0.006f, 0f), new Vector3(6.4f, 0.01f, 0.1f), null, false);
            for (int i = 0; i < 16; i++)
                Outdoor.Solid("Check", Neon.Cube, i % 2 == 0 ? white : Outdoor.Paint(new Color(0.1f, 0.1f, 0.12f)), lines,
                    new Vector3(-3f + i * 0.4f, 0.007f, Length), new Vector3(0.4f, 0.01f, 0.4f), null, false);
            var arch = Outdoor.Paint(Look.Teal, 0.4f);
            Outdoor.Solid("Arch Post", Neon.Cube, arch, lines, new Vector3(-3.4f, 2f, Length), new Vector3(0.3f, 4f, 0.3f));
            Outdoor.Solid("Arch Post", Neon.Cube, arch, lines, new Vector3(3.4f, 2f, Length), new Vector3(0.3f, 4f, 0.3f));
            Outdoor.Solid("Arch", Neon.Cube, Outdoor.Paint(Look.Coral, 0.4f), lines, new Vector3(0f, 4.1f, Length), new Vector3(7.1f, 0.8f, 0.3f));
            // Hurdles in three lanes: the two players' and the rival's.
            var bar = Outdoor.Painted(Bands(), Color.white, 0.3f);
            var leg = Outdoor.Paint(new Color(0.25f, 0.25f, 0.28f), 0.4f);
            var racers = new[] { _racers[0], _racers[1], _rival };
            for (int r = 0; r < 3; r++)
                for (int i = 0; i < Count; i++)
                {
                    var hurdle = new GameObject("Hurdle").transform;
                    hurdle.SetParent(_world, false);
                    Outdoor.Solid("Bar", Neon.Cube, bar, hurdle, new Vector3(0f, 0.84f, 0f), new Vector3(1.1f, 0.12f, 0.04f));
                    foreach (float x in new[] { -0.52f, 0.52f })
                    {
                        Outdoor.Solid("Leg", Neon.Cube, leg, hurdle, new Vector3(x, 0.42f, 0f), new Vector3(0.04f, 0.84f, 0.04f));
                        Outdoor.Solid("Foot", Neon.Cube, leg, hurdle, new Vector3(x, 0.02f, -0.2f), new Vector3(0.05f, 0.04f, 0.45f));
                    }
                    racers[r].hurdles[i] = hurdle;
                }
            _rivalBody = Runner.Wrap("Rival", transform, Opponent(1), Outdoor.Glass(new Color(0.55f, 0.85f, 1f), 0.45f, 0.5f), Outdoor.Glass(new Color(0.3f, 0.6f, 1f), 0.55f, 0.5f));
            var pill = Look.HudPill(ScreenRoot, "Info", 26f);
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -232f), new Vector2(900f, 60f));
            _info = Look.Text(pill.transform, "", 28, Color.white);
            UiKit.Fill(_info.rectTransform);
            PlaceCamera(new Vector3(0f, 2.2f, -4.6f), new Vector3(0f, 1f, 8f));
        }

        static Texture2D _bands;

        /// <summary>White and black bands, as on a real hurdle bar.</summary>
        static Texture2D Bands()
        {
            if (_bands != null) return _bands;
            _bands = new Texture2D(64, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[64 * 4];
            for (int x = 0; x < 64; x++)
                for (int y = 0; y < 4; y++)
                    pixels[y * 64 + x] = (x / 16) % 2 == 0 ? new Color32(245, 245, 245, 255) : new Color32(30, 30, 35, 255);
            _bands.SetPixels32(pixels);
            _bands.Apply();
            _bands.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _bands;
        }

        protected override void OnRoundStart()
        {
            foreach (var r in new[] { _racers[0], _racers[1], _rival })
            {
                r.meter.Reset();
                r.distance = r.speed = r.time = r.stumble = 0f;
                r.flight = -1f;
                r.next = r.cleared = r.knocked = 0;
                r.finished = false;
                for (int i = 0; i < Count; i++)
                {
                    r.down[i] = false;
                    r.hurdles[i].localRotation = Quaternion.identity;
                }
            }
            _clock = 0f;
            _over = false;
            _rivalSpeed = Random.Range(6.6f, 7.4f) * Prefs.Pace;
            _rivalBody.gameObject.SetActive(PlayerCount < 2);
            ArcadeSfx.Play(ArcadeSfx.Gun, 0.9f);
            ArcadeSfx.Crowd(0.35f);
        }

        protected override void OnPlay(float dt)
        {
            if (_over)
            {
                // A moment to see the finish before the results.
                _overWait -= dt;
                Place(dt);
                if (_overWait <= 0f) FinishRound();
                return;
            }
            _clock += dt;
            bool all = true;
            for (int p = 0; p < PlayerCount; p++)
            {
                Move(p, _racers[p], BodyOf(p), dt);
                all &= _racers[p].finished;
            }
            if (PlayerCount < 2) MoveRival(dt);
            Place(dt);
            Info();
            if (all)
            {
                _over = true;
                _overWait = 1.5f;
            }
        }

        void Move(int p, Racer r, BodySpace body, float dt)
        {
            if (r.finished) return;
            r.time += dt;
            r.meter.Update(body, dt, Prefs.Pace);
            float target = r.meter.Speed;
            // A stumble slows the runner for a moment.
            if (r.stumble > 0f)
            {
                r.stumble -= dt;
                target *= 0.45f;
            }
            r.speed = Mathf.MoveTowards(r.speed, target, dt * 8f);
            r.distance += r.speed * dt;
            if (r.flight >= 0f)
            {
                r.flight += dt;
                if (r.flight > 0.5f) r.flight = -1f;
            }
            if (r.next < Count)
            {
                float h = HurdleAt(r.next);
                // A jump in front of the hurdle clears it.
                if (r.flight < 0f && r.distance > h - Before && r.distance < h + After && body.Visible && body.Rise > JumpRise)
                {
                    r.flight = 0f;
                    r.cleared++;
                    r.next++;
                    PoseRecorder.Action("jump");
                    AddScore(p, 20, new Vector3(LaneX(p), 1.9f, 2.5f), PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow, "PREPONA! +20");
                    ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.6f, 1.2f);
                }
                else if (r.distance >= h + After)
                {
                    Knock(r, r.next);
                    r.next++;
                    AddScore(p, -15, new Vector3(LaneX(p), 1.9f, 2.5f), Look.Coral, PlayerCount > 1 ? $"{NameOf(p)}: SRUŠENO -15" : "SRUŠENO! -15");
                    ArcadeSfx.Play(ArcadeSfx.Thud, 0.8f);
                    Shake(0.03f);
                }
            }
            if (r.distance >= Length)
            {
                r.finished = true;
                r.distance = Length;
                bool first = PlayerCount > 1 ? !_racers[1 - p].finished : !_rival.finished;
                int points = Mathf.Max(0, Mathf.RoundToInt((25f - r.time) * 20f)) + (first ? 200 : 0);
                AddScore(p, points, new Vector3(LaneX(p), 2.3f, 3f), PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow,
                    first ? $"PRVI! {r.time:0.00} s" : $"{r.time:0.00} s");
                ArcadeSfx.Play(first ? ArcadeSfx.Cheer : ArcadeSfx.Pop, 0.7f);
                if (PlayerCount < 2)
                {
                    float best = PlayerPrefs.GetFloat(RecordKey, 0f);
                    if (best <= 0f || r.time < best) PlayerPrefs.SetFloat(RecordKey, r.time);
                }
                FileLog.Write($"[Hurdles] P{p + 1} finished in {r.time:0.00} s, cleared {r.cleared}, knocked {r.knocked}");
            }
        }

        void Knock(Racer r, int i)
        {
            r.knocked++;
            r.down[i] = true;
            r.stumble = 0.8f;
        }

        void MoveRival(float dt)
        {
            var r = _rival;
            if (r.finished) return;
            r.time += dt;
            r.speed = Mathf.MoveTowards(r.speed, _rivalSpeed, dt * 4f);
            r.distance += r.speed * dt;
            if (r.next < Count && r.distance > HurdleAt(r.next) - 1.2f)
            {
                r.next++;
                r.flight = 0f;
            }
            if (r.flight >= 0f && (r.flight += dt) > 0.5f) r.flight = -1f;
            if (r.distance >= Length)
            {
                r.finished = true;
                r.distance = Length;
            }
            _rivalBody.Run(r.finished ? 0f : r.speed, dt);
        }

        void Place(float dt)
        {
            bool two = PlayerCount > 1;
            float follow = two ? Mathf.Min(_racers[0].distance, _racers[1].distance) : _racers[0].distance;
            _follow = dt <= 0f ? follow : Mathf.Lerp(_follow, follow, 1f - Mathf.Exp(-dt / 0.2f));
            _world.position = new Vector3(0f, 0f, -_follow);
            float rivalX = Lane;
            for (int i = 0; i < Count; i++)
            {
                for (int p = 0; p < 2; p++)
                {
                    var r = _racers[p];
                    r.hurdles[i].localPosition = new Vector3(LaneX(p), 0f, HurdleAt(i));
                    r.hurdles[i].gameObject.SetActive(p < PlayerCount);
                    // A knocked hurdle lies forward.
                    r.hurdles[i].localRotation = Quaternion.Slerp(r.hurdles[i].localRotation, r.down[i] ? Quaternion.Euler(80f, 0f, 0f) : Quaternion.identity, dt * 10f);
                }
                _rival.hurdles[i].localPosition = new Vector3(rivalX, 0f, HurdleAt(i));
                _rival.hurdles[i].gameObject.SetActive(!two);
            }
            float rivalY = _rival.flight >= 0f ? Mathf.Sin(_rival.flight / 0.5f * Mathf.PI) * 0.5f : 0f;
            _rivalBody.transform.position = new Vector3(rivalX, rivalY, _rival.distance - _follow);
            for (int p = 0; p < (two ? 2 : 1); p++)
            {
                var r = _racers[p];
                var avatar = AvatarOf(p);
                var body = BodyOf(p);
                if (avatar == null || body == null) continue;
                if (body.Visible && dt > 0f) r.laneCentre = Mathf.Lerp(r.laneCentre, body.Hips.x, 1f - Mathf.Exp(-dt / 0.8f));
                float y = r.flight >= 0f ? Mathf.Sin(r.flight / 0.5f * Mathf.PI) * 0.45f : 0f;
                avatar.offset = new Vector3(LaneX(p) - r.laneCentre, y, r.distance - _follow);
            }
        }

        void Info()
        {
            string Line(int p, Racer r) => $"{(PlayerCount > 1 ? NameOf(p) + ": " : "")}{r.distance:0} m · prepone {r.cleared}/{Count}";
            _info.text = PlayerCount > 1 ? $"{Line(0, _racers[0])}     {Line(1, _racers[1])}" : $"{Line(0, _racers[0])} · {_clock:0.0} s";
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
            string Line(int p) => $"{NameOf(p)}: {(_racers[p].finished ? $"{_racers[p].time:0.00} s" : $"{_racers[p].distance:0} m")} · srušeno {_racers[p].knocked}";
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{Line(0)}\n{Line(1)}";
        }

        protected override string ResultText(bool record, int best)
        {
            var r = _racers[0];
            float top = PlayerPrefs.GetFloat(RecordKey, 0f);
            string time = r.finished ? $"{r.time:0.00} s" : $"{r.distance:0} m";
            string vs = _rival.finished && (!r.finished || _rival.time < r.time) ? "suparnik je bio brži" : "pobijedio si suparnika!";
            return $"{time}|{vs} · srušeno {r.knocked} · rekord {(top > 0f ? $"{top:0.00} s" : "–")}";
        }

        // ---------- The simulated players: run, and jump a metre before each hurdle ----------

        bool Jumping(int p)
        {
            var r = _racers[p];
            if (Current != Phase.Play || r.next >= Count || r.finished) return false;
            float h = HurdleAt(r.next) - p * 0.3f;
            return r.distance > h - 1.3f && r.distance < h - 0.2f;
        }

        Vector3? Leg(int p, int side)
        {
            if (Current != Phase.Play || _racers[p].finished || Jumping(p)) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * (4.8f - p * 0.4f) + side * Mathf.PI);
            return s < 0.2f ? (Vector3?)null : new Vector3(side == 0 ? 0.1f : -0.1f, -0.45f, -0.9f);
        }

        Vector3? Arm(BodySpace body, int side)
        {
            if (Current != Phase.Play) return null;
            float s = Mathf.Sin(Time.time * Mathf.PI * 4.6f + side * Mathf.PI);
            return new Vector3(body.Shoulders.x + (side == 0 ? -0.25f : 0.25f), body.Shoulders.y - 0.3f - s * 0.15f, 0.3f);
        }

        public Vector3? BotLeg(int side) => Leg(0, side);
        public Vector3? BotHand(int side) => Arm(Body, side);
        public float? BotStep() => null;
        public float BotLift() => Jumping(0) ? 0.35f : 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                int player = p;
                BotDriver.Drive(simulators[p], side => Arm(body, side), null, Jumping(player) ? 0.35f : 0f, side => Leg(player, side));
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: " + string.Join("; ", Enumerable.Range(0, PlayerCount).Select(p =>
                $"P{p + 1} {(_racers[p].finished ? $"{_racers[p].time:0.00} s" : $"{_racers[p].distance:0} m")}, cleared {_racers[p].cleared}, knocked {_racers[p].knocked}")) +
                (PlayerCount < 2 ? $"; rival {(_rival.finished ? $"{_rival.time:0.00} s" : $"{_rival.distance:0} m")}" : "");
            bool ok = true;
            for (int p = 0; p < PlayerCount; p++) ok &= _racers[p].finished && _racers[p].cleared >= 4;
            return ok;
        }
    }
}
