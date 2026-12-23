using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Utrka na vodi: three laps of a bay on stand-up water craft against three rivals (two for two players, on a split
    /// screen). Leaning, a step to the side or turning the bars steers; hands on the bars give power. The inside of a
    /// bend is shorter, but speed carries the craft outwards. Stretches of rough water (chop) shake the craft: a rider
    /// who bends the knees there keeps the speed, one who stands straight is thrown about and slows down, as on a real
    /// stand-up craft. Right behind somebody it is faster.
    /// </summary>
    public sealed class RaceGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float TopSpeed = 21f, TurboSpeed = 28f, IdleSpeed = 9f, SideSpeed = 8.5f, Carry = 0.45f, TurboSeconds = 1.5f, Gravity = 11f;
        const int MostCans = 3;

        protected override string Title => "UTRKA NA VODI";
        protected override bool TwoPlayers => true;
        protected override bool Timed => false;
        protected override float RoundSeconds => 600f;
        protected override string HowTo =>
            "Tri kruga protiv suparnika!\nRuke naprijed na volan za gas. Nagni se ili zakorači za skretanje.\nNarančaste bove obiđi izvana (inače kazna 3 s). U oštrom zavoju povuci ruke k sebi i nagni se.\nNA VALOVIMA savij koljena.";
        protected override string RivalLine => $"{Rivals.Name("Jetski", false)} i društvo  ·  {Rivals.Line("Jetski")}";
        protected override Color Accent => Look.TealBright;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Bay);

        sealed class Racer
        {
            public int player = -1;
            public string name;
            public Color colour;
            public PoseCharacter person;
            public BodySpace body;
            public Transform craft;
            public TrailRenderer wake;
            // Metres raced, metres right of the middle, speeds.
            public float s, d, v, vd, steer, up, upSpeed, roll;
            public bool gas, trick, knees, rough;
            public int cans, place, tricks, bumps, fired;
            public float turboUntil = -9f, slowUntil = -9f, finished = -1f, rampAt = -9f, best = 999f, lapFrom;
            public int lap, item, buoyLap = -1, buoyNext, penalties, sharpTurns;
            public bool easedThisBend, easing;
            // Player.
            public float home;
            public bool placed;
            public int squat, jump;
            // Computer.
            public float skill, line, lineFor, think;
            public Puppet puppet;
            public bool Human => player >= 0;
        }

        sealed class Item
        {
            public int kind; // 0 rough water
            public float length;
            public float s, d, back;
            public Transform t;
        }

        const int Racers = 4;
        readonly Racer[] _racers = new Racer[Racers];
        readonly List<Item> _items = new List<Item>();
        readonly PoseCharacter[] _rivals = new PoseCharacter[3];
        PoseCharacter[] _people;
        RaceCourse _course;
        SplitScreen _split;
        readonly Text[] _place = new Text[2], _info = new Text[2], _cans = new Text[2];
        Image[] _dots;
        int _laps = 3;
        float _clock, _overAt = -1f;
        string _rivalNote = "";

        public bool Versus { get; private set; }
        Racer Me(int p) => _racers[p];

        protected override void Build()
        {
            _course = new RaceCourse();
            _course.Build(Stage.transform);
            TurnBuoys();
            _people = new[] { Avatar.character, Avatar2 != null ? Avatar2.character : null };
            Avatar.enabled = false;
            if (Avatar2 != null) Avatar2.enabled = false;
            for (int i = 0; i < 3; i++) _rivals[i] = TakeCharacter("Opponent " + (i + 1));
            var colours = new[] { PlayersView.Colors[0], PlayersView.Colors[1], new Color(0.98f, 0.78f, 0.2f), new Color(0.5f, 0.32f, 0.75f) };
            for (int i = 0; i < Racers; i++)
            {
                var r = _racers[i] = new Racer { colour = colours[i], puppet = new Puppet() };
                r.craft = RaceCourse.Craft(transform, colours[i]);
                var wake = new GameObject("Wake").AddComponent<TrailRenderer>();
                wake.transform.SetParent(transform, false);
                wake.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                wake.alignment = LineAlignment.TransformZ;
                wake.time = 1.5f;
                wake.minVertexDistance = 0.5f;
                wake.widthCurve = new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(1f, 3.4f));
                wake.sharedMaterial = Neon.Particles(new Color(1f, 1f, 1f, 0.75f));
                wake.sharedMaterial.SetTexture("_BaseMap", Foam());
                wake.textureMode = LineTextureMode.Tile;
                wake.colorGradient = new Gradient { alphaKeys = new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.3f, 0.5f), new GradientAlphaKey(0f, 1f) } };
                r.wake = wake;
            }
            Items();
            _split = new SplitScreen(ScreenRoot, Stage.View, false);
            Screen_();
            Seat(false);
        }

        static Texture2D Foam() => Scenery.Texture("Foam", 64, 64, (u, v) =>
        {
            float n = Mathf.PerlinNoise(u * 9f, v * 9f) * 0.6f + Mathf.PerlinNoise(u * 23f + 5f, v * 23f) * 0.4f, edge = Mathf.Abs(v - 0.5f) * 2f;
            return new Color(1f, 1f, 1f, Mathf.Clamp01((n - 0.38f) * 3f) * Mathf.Clamp01((1f - edge) * 3f) * (0.35f + edge * 0.65f));
        });

        void Items()
        {
            // Rough water: white crests across the whole course for a stretch, on the straights where the wind gets in.
            var crest = Neon.Fade(new Color(1f, 1f, 1f, 0.85f), Foam());
            foreach (var (share, length) in new[] { (0.1f, 26f), (0.3f, 22f), (0.5f, 30f), (0.72f, 24f), (0.88f, 20f) })
            {
                var item = new Item { kind = 0, s = share * _course.Length, length = length };
                item.t = new GameObject("Chop").transform;
                item.t.SetParent(transform, false);
                for (float along = 0f; along < length; along += 2.2f)
                    for (float across = -RaceCourse.HalfWidth + 1f; across < RaceCourse.HalfWidth; across += 3.1f)
                    {
                        float s = item.s + along + Random.Range(-0.6f, 0.6f), d = across + Random.Range(-0.8f, 0.8f);
                        var foam = Outdoor.Solid("Crest", Neon.Quad, crest, item.t, _course.At(s, d, 0.06f), new Vector3(Random.Range(1.6f, 2.8f), Random.Range(0.4f, 0.8f), 1f),
                            Quaternion.LookRotation(Vector3.down, _course.Along(s)) * Quaternion.Euler(0f, 0f, Random.Range(-15f, 15f)), false);
                        foam.transform.SetParent(item.t, true);
                    }
                _items.Add(item);
            }
        }

        void Screen_()
        {
            for (int p = 0; p < 2; p++)
            {
                var area = _split.Area(p);
                var pill = Look.HudPill(area, "Race", 24f);
                UiKit.Place(pill.rectTransform, new Vector2(0f, 0f), new Vector2(36f, p == 0 ? 96f : 96f), new Vector2(430f, 120f));
                _place[p] = Look.Text(pill.transform, "", 74, Color.white, TextAnchor.MiddleLeft);
                UiKit.Place(_place[p].rectTransform, new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(150f, 110f));
                _info[p] = Look.Text(pill.transform, "", 27, Color.white, TextAnchor.MiddleLeft);
                UiKit.Place(_info[p].rectTransform, new Vector2(0f, 0.5f), new Vector2(158f, 22f), new Vector2(260f, 40f));
                _cans[p] = Look.Text(pill.transform, "", 27, Look.Yellow, TextAnchor.MiddleLeft);
                UiKit.Place(_cans[p].rectTransform, new Vector2(0f, 0.5f), new Vector2(158f, -22f), new Vector2(260f, 40f));
            }
            // A small map of the course with everybody on it.
            var map = Look.HudPill(ScreenRoot, "Map", 24f);
            UiKit.Place(map.rectTransform, new Vector2(1f, 0.5f), new Vector2(-30f, 0f), new Vector2(190f, 300f));
            Vector2 OnMap(Vector3 at) => new Vector2((at.x - 60f) * 1.05f, (at.z - 46f) * 1.05f);
            for (float s = 0f; s < _course.Length; s += 9f)
            {
                var dot = Look.Image(map.transform, "Way", Look.Round, new Color(1f, 1f, 1f, 0.45f));
                UiKit.Place(dot.rectTransform, new Vector2(0.5f, 0.5f), OnMap(_course.Middle(s)), new Vector2(7f, 7f));
                dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            }
            _dots = new Image[Racers];
            for (int i = Racers - 1; i >= 0; i--)
            {
                _dots[i] = Look.Image(map.transform, "Racer", Look.Round, _racers[i].colour);
                _dots[i].rectTransform.anchorMin = _dots[i].rectTransform.anchorMax = _dots[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);
                _dots[i].rectTransform.sizeDelta = new Vector2(i < 2 ? 22f : 16f, i < 2 ? 22f : 16f);
            }
            _onMap = OnMap;
        }

        System.Func<Vector3, Vector2> _onMap;

        void Seat(bool versus)
        {
            Versus = versus;
            float skill = Rivals.Skill("Jetski");
            foreach (var r in _rivals) if (r != null) r.gameObject.SetActive(false);
            for (int i = 0, rival = 0; i < Racers; i++)
            {
                var r = _racers[i];
                r.player = i == 0 ? 0 : i == 1 && versus ? 1 : -1;
                if (r.Human)
                {
                    r.name = NameOf(i);
                    r.person = _people[i];
                    r.body = BodyOf(i);
                    r.placed = false;
                }
                else
                {
                    r.name = Rivals.Other("Jetski", rival, rival == 1);
                    r.skill = Mathf.Clamp01(skill - rival * 0.13f);
                    r.person = _rivals[rival == 1 ? 1 : rival == 0 ? 0 : 2];
                    r.body = null;
                    rival++;
                }
                if (r.person != null) r.person.gameObject.SetActive(true);
            }
            if (_people[1] != null) _people[1].gameObject.SetActive(versus);
            _split.Set(versus, 58f, 44f);
            Line_();
        }

        /// <summary>On the start line, side by side.</summary>
        void Line_()
        {
            float[] places = Versus ? new[] { -2.2f, 2.2f, -6.2f, 6.2f } : new[] { -2f, 2f, -6f, 6f };
            for (int i = 0; i < Racers; i++)
            {
                var r = _racers[i];
                r.s = -5f;
                r.d = places[i];
                r.v = r.vd = r.steer = r.up = r.upSpeed = r.roll = 0f;
                r.lap = r.tricks = r.bumps = r.fired = r.item = r.buoyNext = r.penalties = r.sharpTurns = 0;
                r.buoyLap = -1;
                r.easedThisBend = r.easing = false;
                r.cans = 0;
                r.place = i + 1;
                r.turboUntil = r.slowUntil = r.rampAt = -9f;
                r.finished = -1f;
                r.best = 999f;
                r.lapFrom = 0f;
                r.trick = false;
                r.wake.Clear();
            }
            foreach (var item in _items) { item.back = -1f; item.t.gameObject.SetActive(true); }
        }

        protected override void OnPlayersChosen()
        {
            HidePlayerScores();
            ShowScorePanel(false);
            Seat(PlayerCount > 1);
        }

        protected override void OnRoundStart()
        {
            foreach (var r in _racers) if (r != null) Replay.Track(r.craft);
            _laps = Session.Current is Session.Mode.Party or Session.Mode.Tournament or Session.Mode.TimeAttack ? 2 : 3;
            _clock = 0f;
            _overAt = -1f;
            _rivalNote = "";
            Line_();
            foreach (var r in _racers)
            {
                if (!r.Human) continue;
                if (r.body.Visible) r.home = r.body.Hips.x;
                r.squat = r.jump = r.body.Motion.Now;
            }
            ArcadeSfx.Crowd(0.1f);
            ArcadeSfx.Ambience(ArcadeSfx.Stream, 0.3f);
            FileLog.Write($"[Race] {(Versus ? "two players" : "one player")}, {_laps} laps of {_course.Length:0} m, rivals' skill {Rivals.Skill("Jetski"):0.00}");
        }

        // ---------- The race ----------

        protected override void OnPlay(float dt)
        {
            _clock += dt;
            foreach (var r in _racers)
            {
                if (r.Human && r.finished < 0f) Steer(r, dt);
                else Drive_(r, dt);
                Sail(r, dt);
                Buoys(r);
                Touch(r);
            }
            Contacts(dt);
            Order();
            foreach (var item in _items)
                if (item.back > 0f && _clock > item.back) { item.back = -1f; item.t.gameObject.SetActive(true); }
            bool all = true;
            for (int p = 0; p < (Versus ? 2 : 1); p++) all &= _racers[p].finished >= 0f;
            if (all && _overAt < 0f) Finish();
            if (_overAt >= 0f && _clock > _overAt) FinishRound();
        }

        // ---------- Turn buoys and sharp turns (research 23.12.) ----------

        /// <summary>A big buoy at the inside of each sharp bend: round it on the outside, or a 3 s penalty.</summary>
        const float SharpBend = 0.6f, BuoyIn = 3.5f, PenaltySeconds = 3f, EaseCarry = 0.5f;
        const int SharpTurnPoints = 20;
        readonly List<(float s, float d)> _turnBuoys = new List<(float, float)>();

        void TurnBuoys()
        {
            float most = 0f;
            for (float s = 0f; s < _course.Length; s += RaceCourse.Step) most = Mathf.Max(most, Mathf.Abs(_course.Bend(s)));
            if (most <= 0f) return;
            var orange = Outdoor.Paint(new Color(1f, 0.5f, 0.12f), 0.5f);
            var white = Outdoor.Paint(Color.white, 0.4f);
            for (float s = 0f; s < _course.Length; s += RaceCourse.Step)
            {
                float b = Mathf.Abs(_course.Bend(s));
                if (b < most * SharpBend) continue;
                // The middle of the bend: the sharpest point within 15 m either way.
                bool apex = true;
                for (float o = -15f; o <= 15f && apex; o += RaceCourse.Step) apex = Mathf.Abs(_course.Bend(s + o)) <= b || o == 0f;
                if (!apex || _turnBuoys.Count > 0 && s - _turnBuoys[_turnBuoys.Count - 1].s < 30f) continue;
                float d = Mathf.Sign(_course.Bend(s)) * (RaceCourse.HalfWidth - BuoyIn);
                _turnBuoys.Add((s, d));
                var buoy = new GameObject("Turn Buoy").transform;
                buoy.SetParent(Stage.transform, false);
                buoy.position = _course.At(s, d, 0.1f);
                Outdoor.Solid("Float", Neon.Cylinder, orange, buoy, new Vector3(0f, 0.9f, 0f), new Vector3(1.1f, 0.9f, 1.1f));
                Outdoor.Solid("Band", Neon.Cylinder, white, buoy, new Vector3(0f, 1.3f, 0f), new Vector3(1.12f, 0.15f, 1.12f), null, false);
                Outdoor.Solid("Top", Outdoor.Cone, orange, buoy, new Vector3(0f, 2.1f, 0f), new Vector3(0.9f, 0.7f, 0.9f));
            }
            FileLog.Write($"[Race] {_turnBuoys.Count} turn buoys");
        }

        /// <summary>Passing a turn buoy, and easing off in a sharp turn: hands pulled back to the body with a lean.</summary>
        void Buoys(Racer r)
        {
            if (!r.Human || r.finished >= 0f || _turnBuoys.Count == 0) return;
            var (bs, bd) = _turnBuoys[r.buoyNext];
            float lapS = Mathf.Repeat(r.s, _course.Length);
            int lap = Mathf.FloorToInt(Mathf.Max(0f, r.s) / _course.Length);
            if (lap == r.buoyLap || lapS < bs || lapS > bs + 25f) return;
            r.buoyNext = (r.buoyNext + 1) % _turnBuoys.Count;
            if (r.buoyNext == 0) r.buoyLap = lap;
            // On the inside of the buoy: cut the turn.
            if (r.d * Mathf.Sign(bd) > Mathf.Abs(bd))
            {
                r.penalties++;
                r.slowUntil = _clock + PenaltySeconds;
                _split.Call(r.player, "BOVA S KRIVE STRANE!\n<size=44>kazna 3 s</size>", Look.Coral, 1.6f, 64);
                ArcadeSfx.Play(ArcadeSfx.Horn, 0.6f);
                FileLog.Write($"[Race] {r.name} cut turn buoy at {bs:0} m (side {r.d:0.0} vs buoy {bd:0.0})");
            }
        }

        bool Sharp(float s) => _turnBuoys.Exists(b => Mathf.Abs(Mathf.Repeat(s - b.s + 20f, _course.Length) - 20f) < 20f);

        void Steer(Racer r, float dt)
        {
            var body = r.body;
            if (!body.Visible || body.Doubtful) { if (Mathf.Repeat(_clock, 4f) < dt) FileLog.Write($"[Race] {r.name}: not seen ({(body.Visible ? "doubtful" : "away")}) at {r.s:0} m"); r.gas = false; r.steer = Mathf.MoveTowards(r.steer, 0f, dt * 3f); return; }
            Vector3 left = body.Hand(0), right = body.Hand(1);
            if (Mathf.Repeat(_clock, 10f) < dt) FileLog.Write($"[Race] {r.name}: {r.s:0} m, side {r.d:0.0}, speed {r.v:0.0}, gas {r.gas}, steer {r.steer:0.00}, hands {left.y - body.Hips.y:0.00}/{right.y - body.Hips.y:0.00} over the hips, lean {body.Motion.Lean:0.00}, hips {body.Hips.x - r.home:0.00}");
            // Hands on the bars: off the hips and not above the head.
            r.gas = left.y > body.Hips.y + 0.04f && right.y > body.Hips.y + 0.04f;
            // The room's middle follows slowly, so a player who drifts does not steer for ever.
            r.home = Mathf.Lerp(r.home, body.Hips.x, 1f - Mathf.Exp(-dt / 9f));
            float turn = r.gas ? Mathf.Clamp((left.y - right.y) * 1.5f, -0.6f, 0.6f) : 0f;
            // Easing off: in a sharp turn, both hands pulled back to the body together with a lean.
            bool back = Mathf.Max(left.z, right.z) < 0.12f && r.gas;
            r.easing = back && Sharp(r.s) && Mathf.Abs(body.Motion.Lean) > 0.04f;
            if (!Sharp(r.s)) r.easedThisBend = false;
            else if (r.easing && !r.easedThisBend)
            {
                r.easedThisBend = true;
                r.sharpTurns++;
                AddPoints(r.player, SharpTurnPoints);
                _split.Call(r.player, $"OŠTAR ZAVOJ +{SharpTurnPoints}", Color.white, 0.9f, 50);
            }
            float want = Mathf.Clamp(Soft(body.Motion.Lean, 0.02f) * 4.2f + Soft(body.Hips.x - r.home, 0.05f) * 2f + (Mathf.Abs(turn) > 0.12f ? turn : 0f), -1f, 1f);
            r.steer = Mathf.Lerp(r.steer, want, 1f - Mathf.Exp(-dt / 0.07f));
            // Knees bent: the hips a little lower than when standing.
            r.knees = body.Rise < -0.06f;
        }

        static float Soft(float value, float zone) => Mathf.Sign(value) * Mathf.Max(0f, Mathf.Abs(value) - zone);

        /// <summary>The computer's driver: a line through the bends and round the rocks, cans when they pay, small mistakes when it is weak.</summary>
        void Drive_(Racer r, float dt)
        {
            r.think -= dt;
            if (r.think <= 0f)
            {
                r.think = Random.Range(0.35f, 0.8f);
                float bend = 0f;
                for (float ahead = 6f; ahead < 40f; ahead += 6f) bend += _course.Bend(r.s + ahead) / 6f;
                r.line = Mathf.Clamp(bend * 260f, -1f, 1f) * 5.5f * Mathf.Lerp(0.35f, 1f, r.skill) + Random.Range(-1.6f, 1.6f) * (1f - r.skill);
                // A better rider bends the knees in rough water more often.
                r.knees = Random.value < Mathf.Lerp(0.35f, 0.95f, r.skill);
            }
            r.gas = true;
            float want = Mathf.Clamp((r.line - r.d) * 0.28f - r.vd * 0.05f + _course.Bend(r.s + 6f) * 22f, -1f, 1f);
            r.steer = Mathf.Lerp(r.steer, want, 1f - Mathf.Exp(-dt / 0.12f));
        }

        float Ahead(float item, float from) => Mathf.Repeat(item - from, _course.Length);

        void Sail(Racer r, float dt)
        {
            bool turbo = false, slow = _clock < r.slowUntil;
            r.rough = Rough(r.s);
            // Rough water throws a rider who stands straight about.
            if (r.rough && !r.knees) slow = true;
            float top = r.gas ? TopSpeed : IdleSpeed;
            if (!r.Human)
            {
                // Slower than a perfect run; a little faster when far behind the player, a little slower when far ahead.
                float nearest = Me(0).s;
                if (Versus && Mathf.Abs(Me(1).s - r.s) < Mathf.Abs(nearest - r.s)) nearest = Me(1).s;
                top = Mathf.Lerp(18f, 21.3f, r.skill) * (1f + Mathf.Clamp((nearest - r.s) / 60f, -1f, 1f) * 0.045f);
            }
            if (r.finished >= 0f) top *= 0.6f;
            // Behind somebody the water is flat and the air is still.
            foreach (var other in _racers)
                if (other != r && other.s - r.s > 2.5f && other.s - r.s < 11f && Mathf.Abs(other.d - r.d) < 1.6f) { top *= 1.06f; break; }
            if (turbo) top = TurboSpeed;
            if (slow) top *= r.rough ? 0.72f : 0.5f;
            bool outside = Mathf.Abs(r.d) > RaceCourse.HalfWidth - 0.3f;
            if (outside && r.up <= 0f) top *= 0.6f;
            // Hard steering costs a little speed.
            top *= 1f - 0.07f * Mathf.Abs(r.steer);
            r.v = Mathf.MoveTowards(r.v, top, dt * (r.v < top ? turbo ? 26f : 8.5f : 13f));
            float bend = _course.Bend(r.s);
            // Easing off in a sharp turn keeps the craft on its line: it slides out half as much.
            float wanted = r.steer * SideSpeed * Mathf.Clamp01(r.v / 14f) - bend * r.v * r.v * Carry * (r.easing ? EaseCarry : 1f);
            if (r.up <= 0.05f) r.vd = Mathf.Lerp(r.vd, wanted, 1f - Mathf.Exp(-dt / 0.22f));
            r.d = Mathf.Clamp(r.d + r.vd * dt, -RaceCourse.HalfWidth, RaceCourse.HalfWidth);
            float before = r.s;
            // The inside of a bend is the shorter way.
            r.s += r.v * dt / Mathf.Clamp(1f - r.d * bend, 0.6f, 1.5f);
            if (r.up > 0f || r.upSpeed > 0f)
            {
                r.up += r.upSpeed * dt;
                r.upSpeed -= Gravity * dt;
                if (r.up <= 0f)
                {
                    r.up = r.upSpeed = 0f;
                    Sparks.Burst(_course.At(r.s, r.d, 0.3f), new Color(0.9f, 0.97f, 1f), 26, 3.6f, 0.1f);
                    if (r.Human) { ArcadeSfx.Play(ArcadeSfx.Splash, 0.8f); Shake(0.06f); }
                }
            }
            int lap = Mathf.FloorToInt(Mathf.Max(0f, r.s) / _course.Length);
            if (lap > r.lap && before > 0f) Lap(r, lap);
        }

        void Lap(Racer r, int lap)
        {
            r.lap = lap;
            float seconds = _clock - r.lapFrom;
            r.lapFrom = _clock;
            r.best = Mathf.Min(r.best, seconds);
            if (lap >= _laps && r.finished < 0f)
            {
                r.finished = _clock;
                Order();
                FileLog.Write($"[Race] {r.name} finished {r.place}. in {_clock:0.0} s, best lap {r.best:0.0} s, tricks {r.tricks}, turbos {r.fired}, bumps {r.bumps}, buoy penalties {r.penalties}, sharp turns eased {r.sharpTurns}");
                if (!r.Human) return;
                Replay.Mark(_course.At(r.s, r.d), r.place == 1 ? "POBJEDA U CILJU" : $"CILJ · {r.place}. MJESTO", r.place == 1 ? 3f : 1f);
                AddPoints(r.player, new[] { 1000, 650, 400, 200 }[r.place - 1]);
                _split.Call(r.player, $"{r.place}. MJESTO!", r.place == 1 ? Look.Yellow : Color.white, 5f, 96);
                ArcadeSfx.Play(r.place == 1 ? ArcadeSfx.Fanfare : ArcadeSfx.Cheer, 0.8f);
                return;
            }
            if (!r.Human || r.finished >= 0f) return;
            _split.Call(r.player, lap == _laps - 1 ? $"ZADNJI KRUG!\n<size=44>{seconds:0.0} s</size>" : $"KRUG {lap + 1}\n<size=44>{seconds:0.0} s</size>", Color.white, 1.8f, 72);
            ArcadeSfx.Play(ArcadeSfx.Bell, 0.6f);
        }

        void Touch(Racer r)
        {
            // Entering rough water: a warning for the player, spray for everyone.
            bool rough = Rough(r.s);
            if (rough && !r.trick && r.Human) _split.Call(r.player, "VALOVI! Savij koljena", Look.Orange, 1f, 56);
            r.trick = rough;
            if (rough && r.v > 10f && Random.value < Time.deltaTime * (r.knees ? 3f : 10f))
                Sparks.Burst(_course.At(r.s, r.d, 0.4f), new Color(0.9f, 0.97f, 1f), r.knees ? 8 : 18, 3f, 0.08f);
            if (rough && !r.knees && r.Human && Random.value < Time.deltaTime * 2f) Shake(0.04f);
        }

        bool Rough(float s)
        {
            foreach (var item in _items)
                if (item.kind == 0 && Mathf.Repeat(s - item.s, _course.Length) < item.length) return true;
            return false;
        }

        /// <summary>Two craft side by side push each other away.</summary>
        void Contacts(float dt)
        {
            for (int i = 0; i < Racers; i++)
                for (int k = i + 1; k < Racers; k++)
                {
                    Racer a = _racers[i], b = _racers[k];
                    if (Mathf.Abs(a.s - b.s) > 2f || Mathf.Abs(a.d - b.d) > 1.15f || Mathf.Abs(a.up - b.up) > 0.8f) continue;
                    float way = a.d >= b.d ? 1f : -1f;
                    if (Mathf.Abs(a.vd - b.vd) > 2.5f && (a.Human || b.Human)) { ArcadeSfx.Play(ArcadeSfx.Thud, 0.5f); Shake(0.05f); }
                    a.vd = way * 3.2f;
                    b.vd = -way * 3.2f;
                    a.d += way * dt * 2f;
                    b.d -= way * dt * 2f;
                }
        }

        void Order()
        {
            foreach (var r in _racers)
            {
                int place = 1;
                foreach (var other in _racers)
                    if (other != r && (r.finished >= 0f ? other.finished >= 0f && other.finished < r.finished : other.finished >= 0f || other.s > r.s)) place++;
                r.place = place;
            }
        }

        void Finish()
        {
            _overAt = _clock + 3.5f;
            if (Versus) return;
            _rivalNote = Rivals.Book("Jetski", Me(0).place == 1, false);
        }

        protected override void OnRoundEnd()
        {
            Order();
            ArcadeSfx.Crowd(0.04f);
            _split.Quiet();
        }

        protected override int Winner() => Me(0).place < Me(1).place ? 0 : 1;

        string Line(Racer r) => $"{r.place}. {r.name}{(r.finished >= 0f ? $" {r.finished:0.0} s" : "")}";

        protected override string ResultText(bool record, int best)
        {
            var me = Me(0);
            var order = (Racer[])_racers.Clone();
            System.Array.Sort(order, (a, b) => a.place.CompareTo(b.place));
            return $"{me.place}. MJESTO|{string.Join("  ·  ", System.Array.ConvertAll(order, Line))}\nNajbolji krug {(me.best < 900f ? $"{me.best:0.0} s" : "–")} {(_rivalNote != "" ? $"  ·  {_rivalNote}" : "")}";
        }

        protected override string TwoPlayerResult()
        {
            string Mine(Racer r) => $"{Line(r)}  ·  najbolji krug {(r.best < 900f ? $"{r.best:0.0} s" : "–")}";
            return $"{NameOf(Winner())} POBJEĐUJE|{Mine(Me(0))}\n{Mine(Me(1))}";
        }

        // ---------- What is seen ----------

        static float Wave(Vector3 at) => Mathf.Sin(at.x * 0.35f + Time.time * 1.6f) * 0.07f + Mathf.Sin(at.z * 0.28f - Time.time * 1.3f) * 0.08f;

        protected override void OnAnyFrame(float dt)
        {
            if (Paused) return;
            foreach (var r in _racers) Show(r, dt);
            for (int i = 0; i < Racers; i++) _dots[i].rectTransform.anchoredPosition = _onMap(_course.At(_racers[i].s, _racers[i].d));
            bool play = Current is Phase.Play or Phase.Countdown;
            _dots[0].transform.parent.gameObject.SetActive(play);
            for (int p = 0; p < 2; p++)
            {
                var r = _racers[p];
                _place[p].transform.parent.gameObject.SetActive(play && r.Human);
                if (!r.Human) continue;
                _place[p].text = $"{r.place}.<size=36>/{Racers}</size>";
                _place[p].color = r.place == 1 ? Look.Yellow : Color.white;
                _info[p].text = Current == Phase.Play && !r.gas && r.finished < 0f ? "RUKE NA VOLAN!" : $"KRUG {Mathf.Min(r.lap + 1, _laps)}/{_laps}  ·  {r.v * 3.6f:0} km/h";
                _cans[p].text = r.rough ? (r.knees ? "VALOVI · koljena savijena" : "VALOVI · SAVIJ KOLJENA!") : "";
                _cans[p].color = r.rough && !r.knees ? Look.Coral : Look.Yellow;
            }
            _split.Tick();
            Cameras(dt);
        }

        void Show(Racer r, float dt)
        {
            Vector3 at = _course.At(r.s, r.d), along = _course.Along(r.s);
            // The nose points where the craft goes, a bit further in a hard turn.
            Vector3 way = (along * Mathf.Max(r.v, 6f) + _course.Right(r.s) * (r.vd + r.steer * 4f)).normalized;
            float yaw = Quaternion.LookRotation(way).eulerAngles.y;
            float water = r.up > 0f ? 0f : Wave(at);
            float plane = Mathf.Clamp01(r.v / TopSpeed);
            Vector3 place = at + Vector3.up * (r.up + water + 0.05f + plane * 0.08f);
            float nose = r.up > 0f ? -r.upSpeed * 5f : -5f * plane + Mathf.Sin(Time.time * 7f + r.d) * 1.2f * plane;
            r.roll = Mathf.Lerp(r.roll, -r.steer * 18f * plane, 1f - Mathf.Exp(-dt / 0.12f));
            var turn = Quaternion.Euler(nose, yaw, r.roll);
            r.craft.SetPositionAndRotation(place, turn);
            r.wake.transform.position = at - way * 1.1f + Vector3.up * 0.06f;
            r.wake.emitting = r.up <= 0.1f && r.v > 3f;
            if (r.v > 12f && r.up <= 0f && Random.value < dt * (Mathf.Abs(r.steer) > 0.5f || _clock < r.turboUntil ? 22f : 7f) && (r.Human || Random.value < 0.4f))
                Sparks.Burst(place - way * 1.1f + turn * Vector3.right * (-Mathf.Sign(r.steer) * 0.4f), new Color(0.92f, 0.98f, 1f), 5, 2.4f, 0.08f);

            Vector3 stand = place + turn * new Vector3(0f, 0.33f, -0.62f);
            var person = r.person;
            if (person == null) return;
            if (r.Human)
            {
                Vector3 hips = new Vector3(r.body.Visible ? r.body.Hips.x : r.home, 0f, 0f);
                person.source = r.body;
                person.pose = null;
                person.turnPivot = hips;
                person.yaw = yaw < 0.5f ? 360f : yaw;
                person.offset = stand - hips;
                person.floor = stand.y;
                return;
            }
            var q = r.puppet;
            Vector3 bar = new Vector3(0f, 0.86f, 0.72f);
            q.left = bar + new Vector3(-0.3f, -r.steer * -0.05f, 0f);
            q.right = bar + new Vector3(0.3f, -r.steer * 0.05f, 0f);
            bool party = r.finished >= 0f && r.place == 1;
            if (party) q.right = new Vector3(0.3f, 1.95f + Mathf.Sin(Time.time * 8f) * 0.08f, 0.1f);
            float soft = 1f - Mathf.Exp(-dt / 0.1f);
            q.dip = Mathf.Lerp(q.dip, (_clock < r.turboUntil ? 0.3f : 0.17f) + (r.up > 0f ? 0.12f : 0f), soft);
            q.bend = Mathf.Lerp(q.bend, party ? 0.05f : 0.3f, soft);
            q.lean = Mathf.Lerp(q.lean, r.steer * 0.22f, soft);
            q.stanceWidth = 0.13f;
            q.stanceDepth = 0.16f;
            q.position = stand;
            q.yaw = yaw;
            q.Solve(dt);
            person.pose = q.joints;
            person.yaw = yaw;
            person.floor = stand.y;
        }

        void Cameras(float dt)
        {
            for (int p = 0; p < (Versus ? 2 : 1); p++)
            {
                var r = _racers[p];
                Vector3 at = _course.At(r.s, r.d), along = (_course.Along(r.s) + _course.Along(r.s + 9f) * 0.8f).normalized, right = new Vector3(along.z, 0f, -along.x);
                bool turbo = _clock < r.turboUntil && Current == Phase.Play;
                float back = turbo ? 6.6f : 5.6f;
                Vector3 eye = at - along * back + Vector3.up * (2.75f + r.up * 0.5f) - right * r.steer * 0.5f, look = at + along * 9f + Vector3.up * (0.9f + r.up * 0.4f) + right * r.steer * 1.4f;
                float soft = 0.09f;
                if (Current == Phase.Ready)
                {
                    float a = Time.time * 0.2f;
                    eye = _course.At(9f, Mathf.Sin(a) * 7f, 2.1f);
                    look = _course.At(-5f, 0f, 1.2f);
                    soft = 0.4f;
                }
                else if (r.finished >= 0f && !Versus)
                {
                    eye = at + along * 5.5f + right * 2.4f + Vector3.up * 1.8f;
                    look = at + Vector3.up * 1.2f;
                    soft = 0.5f;
                }
                var (e, l) = _split.Aim(p, eye, look, soft, dt);
                if (p == 0) PlaceCamera(e, l);
                var view = _split.View(p);
                view.fieldOfView = Mathf.Lerp(view.fieldOfView, (Versus ? 44f : 58f) + (turbo ? 9f : 0f), 1f - Mathf.Exp(-dt / 0.2f));
            }
        }

        // ---------- The simulated players ----------

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => 0f;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length && p < 2; p++)
            {
                var r = _racers[p];
                if (!r.Human || r.body == null) continue;
                float hip = r.body.Hips.x, middle = simulators.Length < 2 ? 0f : p == 0 ? -0.8f : 0.8f, want = 0f, lift = 0f;
                if (Current == Phase.Play)
                {
                    float bend = 0f, line;
                    for (float ahead = 6f; ahead < 40f; ahead += 6f) bend += _course.Bend(r.s + ahead) / 6f;
                    line = Mathf.Clamp(bend * 260f, -1f, 1f) * 5f;

                    want = Mathf.Clamp((line - r.d) * 0.3f - r.vd * 0.08f + _course.Bend(r.s + 6f) * 24f, -1f, 1f);
                    // Knees bent through rough water (the hands go down with the body, the bars too).
                    if (Rough(r.s) || Rough(r.s + 6f)) lift = -0.15f;
                }
                // The simulated person cannot lean: hands on the bars, turned, and a step.
                Vector3 left = new Vector3(hip - 0.25f, 1.4f + want * 0.13f + lift, 0.4f), right = new Vector3(hip + 0.25f, 1.4f - want * 0.13f + lift, 0.4f);
                BotDriver.Exact(simulators[p], left, right, Mathf.Clamp(r.home + want * 0.25f, middle - 0.5f, middle + 0.5f), lift, 2f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = string.Join(" | ", System.Array.ConvertAll(_racers, r => $"{(r.Human ? "P" + (r.player + 1) : $"rival {r.skill:0.00}")} {r.place}. {(r.finished >= 0f ? $"{r.finished:0.0} s" : $"{r.s:0} m")}, lap {r.best:0.0}, bumps {r.bumps}"));
            // For two the players race each other in a tight pack: both must finish and one be near the front.
            bool ok = Me(0).finished >= 0f && (Versus || Me(0).place <= 3);
            if (Versus) ok &= Me(1).finished >= 0f && (Me(0).place <= 2 || Me(1).place <= 2);
            return ok;
        }
    }
}
