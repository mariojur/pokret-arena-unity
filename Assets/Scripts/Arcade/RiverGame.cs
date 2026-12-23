using System.Collections.Generic;
using System.Linq;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Rijeka: ride a raft down a winding river. Lean (or step) left and right to steer; a paddle stroke (a hand
    /// pulled down and back fast at one side) gives a push forward. Rocks and logs knock the raft back. Two players each ride their own raft in their half of the river.
    /// </summary>
    public sealed class RiverGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float Width = 7f, Length = 260f, Cruise = 4.2f, Boost = 2.2f, Steer = 3.2f;
        const string RecordKey = "river.seconds";

        enum Kind { Rock, Log, Star, Gate }

        // Slalom gates (research 23.12., after the rafting rules: a touch costs, a missed gate costs much more).
        const float GateEvery = 22f, GateHalf = 0.8f, GateTouch = 0.35f;
        const int GateClean = 30, GateTouched = 10, GateMissed = -30;
        /// <summary>A back stroke (hands pushed from the hip forwards and up) brakes the raft.</summary>
        const float BackUp = 1.0f, BackForward = 0.5f, BackBrake = 0.6f;

        sealed class Thing
        {
            public Kind kind;
            public Vector3 at;
            public float radius;
            public Transform t;
            public bool done;
        }

        sealed class Raft
        {
            public Transform t;
            public float x, z, speed, push, bump, home, time, steer;
            public int stars, hits, strokes, gates, missed;
            public bool finished;
            public readonly float[] ready = new float[2];
        }

        protected override bool ScoreRival => true;
        protected override string Title => "RIJEKA";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override string HowTo =>
            "Nagni se (ili zakorači) lijevo i desno da upravljaš splavom.\nZaveslaj rukom prema dolje i natrag za brzinu, gurni naprijed za kočenje.\nProđi kroz vrata (zeleni i crveni štap), izbjegni stijene i balvane!";
        protected override Color Accent => Look.TealBright;
        protected override float RoundSeconds => 90f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Park);

        readonly Raft[] _rafts = { new Raft(), new Raft() };
        readonly List<Thing> _things = new List<Thing>();
        Transform _world, _water;
        Material _waterMaterial, _rock, _wood, _star, _buoy, _gateRed, _gateGreen;
        float _follow, _overWait;
        bool _over;
        Text _info;

        /// <summary>The river bends: its middle at a distance.</summary>
        static float Bend(float z) => Mathf.Sin(z * 0.035f) * 2.2f + Mathf.Sin(z * 0.011f + 1f) * 1.4f;

        float Half(int p) => PlayerCount > 1 ? (p == 0 ? -Width * 0.25f : Width * 0.25f) : 0f;
        float Room => PlayerCount > 1 ? Width * 0.25f - 0.6f : Width * 0.5f - 0.8f;

        // Round cartoon trees, reeds and flowering bushes along both banks.
        void BuildWoods(float half, float end) => Outdoor.Woods(_water, Bend, -6f, end, half, half + 2.2f, half + 4.4f, 17, true);

        protected override void Build()
        {
            _world = Stage.transform;
            _waterMaterial = Scenery.Water(new Color(0.14f, 0.52f, 0.5f), new Color(0.04f, 0.3f, 0.34f), new Vector2(0f, 60f), new Vector2(0.03f, 0.6f), 0.42f, 0.05f);
            _rock = Scenery.StoneMaterial;
            _wood = Outdoor.Paint(new Color(0.5f, 0.34f, 0.2f), 0.25f);
            _star = Outdoor.Paint(new Color(1f, 0.82f, 0.2f), 0.7f, true);
            _gateRed = Outdoor.Paint(new Color(0.86f, 0.18f, 0.16f), 0.4f);
            _gateGreen = Outdoor.Paint(new Color(0.12f, 0.6f, 0.3f), 0.4f);
            _buoy = Outdoor.Paint(new Color(0.95f, 0.35f, 0.25f), 0.5f);
            // The river: water strips following the bends between grassy banks.
            var mud = Outdoor.Paint(new Color(0.55f, 0.45f, 0.32f), 0.1f);
            _water = new GameObject("River").transform;
            _water.SetParent(_world, false);
            float half = Width * 0.5f, end = Length + 30f;
            Outdoor.Solid("Water", Scenery.Ribbon(Bend, -10f, end, 1.5f, -half - 0.15f, half + 0.15f, 0.03f, 0.03f), _waterMaterial, _water, Vector3.zero, Vector3.one, null, false);
            Outdoor.Solid("Bank", Scenery.Ribbon(Bend, -10f, end, 0.75f, -half - 0.9f, -half, 0.16f, 0.02f), mud, _water, Vector3.zero, Vector3.one, null, false);
            Outdoor.Solid("Bank", Scenery.Ribbon(Bend, -10f, end, 0.75f, half, half + 0.9f, 0.02f, 0.16f), mud, _water, Vector3.zero, Vector3.one, null, false);
            for (int i = 0; i < 90; i++)
            {
                // Stones along the edge of the water.
                float z = i * end / 90f + Random.Range(0f, 2f), side = i % 2 == 0 ? -1f : 1f, size = Random.Range(0.25f, 0.75f);
                Outdoor.Solid("Stone", Scenery.Stone(i), _rock, _water, new Vector3(Bend(z) + side * (half + Random.Range(0.25f, 0.8f)), 0.06f, z), Vector3.one * size, Quaternion.Euler(0f, i * 77f, 0f), false);
            }
            // The park's stands were placed for the open games; the river bends past some of them
            // so close that the raft would sail through the seats: leave those out here.
            foreach (var stand in _world.GetComponentsInChildren<Transform>(true))
            {
                if (stand.name != "Bleachers") continue;
                Vector3 at = _world.InverseTransformPoint(stand.position);
                if (Mathf.Abs(at.x - Bend(at.z)) < half + 6.5f) stand.gameObject.SetActive(false);
            }
            BuildWoods(half, end);
            for (int p = 0; p < 2; p++)
            {
                var raft = new GameObject("Raft " + (p + 1)).transform;
                raft.SetParent(transform, false);
                for (int i = 0; i < 5; i++)
                    Outdoor.Solid("Log", Neon.Cylinder, _wood, raft, new Vector3(-0.6f + i * 0.3f, 0.05f, 0f), new Vector3(0.28f, 0.9f, 0.28f), Quaternion.Euler(90f, 0f, 0f));
                Outdoor.Solid("Tie", Neon.Cube, Outdoor.Paint(p == 0 ? PlayersView.Colors[0] : PlayersView.Colors[1], 0.4f), raft, new Vector3(0f, 0.2f, 0.6f), new Vector3(1.55f, 0.05f, 0.1f));
                Outdoor.Solid("Tie", Neon.Cube, Outdoor.Paint(p == 0 ? PlayersView.Colors[0] : PlayersView.Colors[1], 0.4f), raft, new Vector3(0f, 0.2f, -0.6f), new Vector3(1.55f, 0.05f, 0.1f));
                _rafts[p].t = raft;
            }
            var pill = Look.HudPill(ScreenRoot, "Info", 26f);
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -232f), new Vector2(980f, 60f));
            _info = Look.Text(pill.transform, "", 28, Color.white);
            UiKit.Fill(_info.rectTransform);
            PlaceCamera(new Vector3(0f, 2.6f, -4.2f), new Vector3(0f, 0.8f, 6f));
        }

        void MakeRiver()
        {
            foreach (var t in _things) Destroy(t.t.gameObject);
            _things.Clear();
            for (float z = 18f; z < Length - 5f; z += Random.Range(7f, 11f) * Mathf.Lerp(1f, 0.75f, z / Length))
            {
                // Something in each half of the river, so both players meet the same kind of trouble.
                for (int half = 0; half < (PlayerCount > 1 ? 2 : 1); half++)
                {
                    float centre = Half(half);
                    float x = centre + Random.Range(-Room, Room);
                    var kind = Random.value < 0.6f ? Kind.Rock : Kind.Log;
                    Add(kind, new Vector3(x, 0f, z));
                }
            }
            // Slalom gates between the rocks: green and red poles over the water; ride between them.
            for (float z = 14f; z < Length - 8f; z += GateEvery)
                for (int half = 0; half < (PlayerCount > 1 ? 2 : 1); half++)
                {
                    float x = Half(half) + Random.Range(-Room, Room) * 0.6f;
                    // Not straight behind a rock: then the gate could not be ridden.
                    foreach (var thing in _things)
                        if (thing.kind != Kind.Gate && Mathf.Abs(thing.at.z - z) < 3f && Mathf.Abs(thing.at.x - x) < 1.3f)
                            x = Mathf.Clamp(thing.at.x + (thing.at.x > Half(half) ? -1.5f : 1.5f), Half(half) - Room, Half(half) + Room);
                    Add(Kind.Gate, new Vector3(x, 0f, z));
                }
        }

        void Add(Kind kind, Vector3 at)
        {
            var thing = new Thing { kind = kind, at = at };
            thing.t = new GameObject(kind.ToString()).transform;
            thing.t.SetParent(_world, false);
            thing.t.localPosition = new Vector3(at.x + Bend(at.z), 0f, at.z);
            switch (kind)
            {
                case Kind.Rock:
                    thing.radius = 0.55f;
                    Outdoor.Solid("Rock", Scenery.Stone(_things.Count), _rock, thing.t, new Vector3(0f, 0.1f, 0f), new Vector3(1.25f, 0.95f, 1.15f), Quaternion.Euler(0f, Random.Range(0f, 360f), 10f));
                    break;
                case Kind.Log:
                    thing.radius = 0.5f;
                    Outdoor.Solid("Log", Neon.Cylinder, _wood, thing.t, new Vector3(0f, 0.1f, 0f), new Vector3(0.35f, 0.8f, 0.35f), Quaternion.Euler(0f, Random.Range(-40f, 40f), 90f));
                    break;
                case Kind.Gate:
                    thing.radius = GateHalf;
                    for (int pole = 0; pole < 2; pole++)
                    {
                        float px = pole == 0 ? -GateHalf : GateHalf;
                        Outdoor.Solid("Gate Pole", Neon.Cylinder, pole == 0 ? _gateGreen : _gateRed, thing.t, new Vector3(px, 1.1f, 0f), new Vector3(0.07f, 0.9f, 0.07f));
                        Outdoor.Solid("Gate Stripe", Neon.Cylinder, _buoy, thing.t, new Vector3(px, 1.4f, 0f), new Vector3(0.075f, 0.12f, 0.075f));
                        Outdoor.Solid("Gate Stripe", Neon.Cylinder, _buoy, thing.t, new Vector3(px, 0.75f, 0f), new Vector3(0.075f, 0.12f, 0.075f));
                    }
                    Outdoor.Solid("Gate Wire", Neon.Cube, _wood, thing.t, new Vector3(0f, 2.05f, 0f), new Vector3(GateHalf * 2f + 0.4f, 0.03f, 0.03f));
                    break;
                default:
                    thing.radius = 0.55f;
                    Outdoor.Solid("Buoy", Neon.Sphere, _buoy, thing.t, new Vector3(0f, 0.1f, 0f), Vector3.one * 0.4f);
                    Outdoor.Solid("Star", Neon.Gem, _star, thing.t, new Vector3(0f, 0.75f, 0f), Vector3.one * 0.35f);
                    break;
            }
            _things.Add(thing);
        }

        protected override void OnRoundStart()
        {
            MakeRiver();
            for (int p = 0; p < 2; p++)
            {
                var r = _rafts[p];
                r.x = Half(p);
                r.z = r.speed = r.push = r.bump = r.time = r.steer = 0f;
                r.stars = r.hits = r.strokes = r.gates = r.missed = 0;
                r.finished = false;
                r.t.gameObject.SetActive(p < PlayerCount);
                var body = BodyOf(p);
                r.home = body != null && body.Visible ? body.Hips.x : 0f;
            }
            _follow = 0f;
            _over = false;
            ArcadeSfx.Crowd(0f);
            ArcadeSfx.Ambience(ArcadeSfx.Stream, 0.35f);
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
                all &= _rafts[p].finished;
            }
            Place(dt);
            Info();
            if (all)
            {
                _over = true;
                _overWait = 1.5f;
            }
        }

        /// <summary>How far the player leans or stands to a side: -1 left to 1 right.</summary>
        float Lean(int p, BodySpace body)
        {
            if (!body.Visible) return 0f;
            float tilt = body.Shoulders.x - body.Hips.x, shift = body.Hips.x - _rafts[p].home;
            return Mathf.Clamp(tilt * 4f + shift * 2.2f, -1f, 1f);
        }

        void Move(int p, float dt)
        {
            var r = _rafts[p];
            var body = BodyOf(p);
            if (r.finished) return;
            r.time += dt;
            r.steer = Mathf.Lerp(r.steer, Lean(p, body), 1f - Mathf.Exp(-dt / 0.15f));
            // Paddle strokes: a hand at the side pulled down fast.
            if (body.Visible)
                for (int side = 0; side < 2; side++)
                {
                    r.ready[side] -= dt;
                    Vector3 v = body.HandSpeed(side);
                    // A back stroke: from the hip forwards and up, brakes (research 23.12.).
                    if (r.ready[side] <= 0f && v.y > BackUp && v.z > BackForward && body.Hand(side).y < body.Shoulders.y)
                    {
                        r.ready[side] = 0.45f;
                        r.push = 0f;
                        r.speed *= BackBrake;
                        r.steer += side == 0 ? -0.3f : 0.3f;
                        ArcadeSfx.Play(ArcadeSfx.Splash, 0.4f, 0.8f);
                        continue;
                    }
                    if (r.ready[side] <= 0f && v.y < -1.3f && body.Hand(side).y < body.Shoulders.y + 0.1f)
                    {
                        r.ready[side] = 0.45f;
                        r.push = Mathf.Min(r.push + 0.9f, 1.6f);
                        r.strokes++;
                        r.steer += side == 0 ? 0.3f : -0.3f;
                        ArcadeSfx.Play(ArcadeSfx.Splash, 0.5f, Random.Range(0.9f, 1.15f));
                        PoseRecorder.Action("paddle");
                    }
                }
            r.push = Mathf.Max(0f, r.push - dt * 0.8f);
            r.bump = Mathf.Max(0f, r.bump - dt);
            float target = (Cruise + Boost * r.push) * Mathf.Sqrt(Prefs.Pace) * (r.bump > 0f ? 0.3f : 1f);
            r.speed = Mathf.MoveTowards(r.speed, target, dt * 4f);
            r.z += r.speed * dt;
            r.x = Mathf.Clamp(r.x + r.steer * Steer * dt, Half(p) - Room - 0.3f, Half(p) + Room + 0.3f);
            var color = PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow;
            foreach (var thing in _things)
            {
                if (thing.kind == Kind.Gate)
                {
                    if (thing.done || r.z < thing.at.z) continue;
                    if (PlayerCount > 1 && (thing.at.x < 0f) != (p == 0)) continue;
                    thing.done = true;
                    Gate(p, r, thing, color);
                    continue;
                }
                if (thing.done || Mathf.Abs(thing.at.z - r.z) > 0.8f || Mathf.Abs(thing.at.x - r.x) > thing.radius + 0.75f) continue;
                if (PlayerCount > 1 && (thing.at.x < 0f) != (p == 0)) continue;
                thing.done = true;
                Vector3 at = thing.t.position + Vector3.up * 1.6f;
                if (thing.kind == Kind.Star)
                {
                    r.stars++;
                    AddCombo(p);
                    int points = 30 + 5 * Mathf.Min(ComboOf(p), 6);
                    AddScore(p, points, at, color, $"+{points}");
                    ArcadeSfx.Play(ArcadeSfx.Pop, 0.8f, 1.5f);
                    Sparks.Burst(thing.t.position + Vector3.up * 0.7f, new Color(1f, 0.85f, 0.3f), 18, 2f, 0.05f);
                    thing.t.gameObject.SetActive(false);
                }
                else
                {
                    r.hits++;
                    r.bump = 0.8f;
                    r.push = 0f;
                    BreakCombo(p);
                    AddScore(p, -20, at, Look.Coral, thing.kind == Kind.Rock ? "STIJENA! -20" : "BALVAN! -20");
                    ArcadeSfx.Play(ArcadeSfx.Thud, 0.9f, 0.8f);
                    Shake(0.05f);
                    Sparks.Drops(thing.t.position + Vector3.up * 0.15f, new Color(0.75f, 0.85f, 0.88f), 60, 3.6f, 0.05f);
                    Sparks.Dust(thing.t.position + Vector3.up * 0.1f, new Color(0.88f, 0.93f, 0.94f), 1.1f);
                }
                FileLog.Write($"[River] P{p + 1} {thing.kind} at {thing.at.z:0} m, raft x {r.x:0.00} vs {thing.at.x:0.00}, steer {r.steer:0.00}");
            }
            if (r.z >= Length)
            {
                r.finished = true;
                bool first = PlayerCount > 1 && !_rafts[1 - p].finished;
                int points = Mathf.Max(0, Mathf.RoundToInt((80f - r.time) * 8f)) + (first ? 150 : 0);
                AddScore(p, points, new Vector3(Half(p), 2.4f, 4f), color, $"CILJ! {r.time:0.0} s");
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.8f);
                if (PlayerCount < 2)
                {
                    float best = PlayerPrefs.GetFloat(RecordKey, 0f);
                    if (best <= 0f || r.time < best) PlayerPrefs.SetFloat(RecordKey, r.time);
                }
                FileLog.Write($"[River] P{p + 1} finished in {r.time:0.0} s, gates {r.gates} (missed {r.missed}), hits {r.hits}, strokes {r.strokes}");
            }
        }

        /// <summary>Through the gate clean, touching a pole, or past it.</summary>
        void Gate(int p, Raft r, Thing gate, Color color)
        {
            float off = Mathf.Abs(r.x - gate.at.x);
            Vector3 at = gate.t.position + Vector3.up * 2.3f;
            if (off < GateHalf - GateTouch)
            {
                r.gates++;
                AddCombo(p);
                AddScore(p, GateClean, at, color, $"VRATA! +{GateClean}");
                ArcadeSfx.Play(ArcadeSfx.Chime, 0.6f, 1.2f);
            }
            else if (off < GateHalf + GateTouch)
            {
                r.gates++;
                AddScore(p, GateTouched, at, Look.Yellow, $"DODIR VRATA +{GateTouched}");
                ArcadeSfx.Play(ArcadeSfx.Click, 0.6f);
            }
            else
            {
                r.missed++;
                BreakCombo(p);
                AddScore(p, GateMissed, at, Look.Coral, $"PROMAŠENA VRATA {GateMissed}");
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.5f);
            }
            FileLog.Write($"[River] P{p + 1} gate at {gate.at.z:0} m: raft x {r.x:0.00} vs {gate.at.x:0.00}");
        }

        void Place(float dt)
        {
            float follow = PlayerCount > 1 ? Mathf.Min(_rafts[0].z, _rafts[1].z) : _rafts[0].z;
            _follow = Mathf.Lerp(_follow, follow, 1f - Mathf.Exp(-dt / 0.25f));
            // The world moves under the rafts and also sideways, so the river stays in the middle of the picture.
            float bend = Bend(_follow + 3f);
            _world.position = new Vector3(-bend, 0f, -_follow);
            // The waves move along with the river, not with the camera.
            if (_waterMaterial.HasProperty("_Offset")) _waterMaterial.SetVector("_Offset", new Vector4(-bend, -_follow, 0f, 0f));
            for (int p = 0; p < PlayerCount; p++)
            {
                var r = _rafts[p];
                float bob = Mathf.Sin(Time.time * 2.2f + p) * 0.03f;
                var at = new Vector3(r.x + Bend(r.z) - bend, bob, r.z - _follow);
                r.t.position = at;
                r.t.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.7f) * 2f, r.steer * 14f, -r.steer * 6f);
                var avatar = AvatarOf(p);
                var body = BodyOf(p);
                if (avatar != null && body != null)
                    avatar.offset = new Vector3(at.x - body.Hips.x, 0.22f + bob, at.z);
            }
            foreach (var thing in _things)
                if (thing.kind == Kind.Star && !thing.done)
                    thing.t.GetChild(1).localRotation = Quaternion.Euler(0f, Time.time * 120f, 0f);
        }

        void Info()
        {
            string Line(int p) => $"{(PlayerCount > 1 ? NameOf(p) + ": " : "")}{_rafts[p].z:0}/{Length:0} m";
            _info.text = PlayerCount > 1 ? $"{Line(0)}     {Line(1)}" : $"{Line(0)} · {_rafts[0].time:0.0} s";
        }

        protected override string ResultText(bool record, int best)
        {
            var r = _rafts[0];
            float top = PlayerPrefs.GetFloat(RecordKey, 0f);
            return $"{FinalScore}|{(r.finished ? $"{r.time:0.0} s" : $"{r.z:0} m")} · udaraca {r.hits} · najbrže {(top > 0f ? $"{top:0.0} s" : "–")}" + (record ? "  ·  NOVI REKORD!" : "");
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            string Line(int p) => $"{NameOf(p)}: {PlayerScores[p]} ({(_rafts[p].finished ? $"{_rafts[p].time:0.0} s" : $"{_rafts[p].z:0} m")})";
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{Line(0)}\n{Line(1)}";
        }

        // ---------- The simulated players: step towards stars and away from rocks; paddle every second ----------

        float Goal(int p)
        {
            var r = _rafts[p];
            float goal = Half(p);
            Thing danger = null, star = null;
            foreach (var thing in _things)
            {
                if (thing.done || thing.at.z < r.z - 0.5f || thing.at.z > r.z + 9f) continue;
                if (PlayerCount > 1 && (thing.at.x < 0f) != (p == 0)) continue;
                if (thing.kind == Kind.Star || thing.kind == Kind.Gate) { if (star == null) star = thing; }
                else if (danger == null) danger = thing;
            }
            if (star != null && (danger == null || star.at.z < danger.at.z || Mathf.Abs(star.at.x - danger.at.x) > 1.4f || star.kind == Kind.Gate)) goal = star.at.x;
            else if (danger != null) goal = danger.at.x > Half(p) ? danger.at.x - 1.5f : danger.at.x + 1.5f;
            return Mathf.Clamp(goal, Half(p) - Room, Half(p) + Room);
        }

        float? Step(int p)
        {
            if (Current != Phase.Play || _rafts[p].finished) return null;
            var r = _rafts[p];
            // Stand to the side to steer, by how far the raft is from where it should be.
            float error = Goal(p) - r.x;
            return r.home + Mathf.Clamp(error * 0.35f, -0.45f, 0.45f);
        }

        Vector3? Hand(int p, BodySpace body, int side)
        {
            if (Current != Phase.Play) return null;
            float cycle = Mathf.Repeat(Time.time + p * 0.4f + side * 0.6f, 1.2f);
            float y = cycle < 0.25f ? body.Shoulders.y - 0.05f - cycle * 2.6f : body.Shoulders.y - 0.05f;
            return new Vector3(body.Shoulders.x + (side == 0 ? -0.4f : 0.4f), y, 0.2f);
        }

        public Vector3? BotHand(int side) => Hand(0, Body, side);
        public float? BotStep() => Step(0);
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                int player = p;
                BotDriver.Drive(simulators[p], side => Hand(player, body, side), Step(player), 0f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: " + string.Join("; ", Enumerable.Range(0, PlayerCount).Select(p =>
                $"P{p + 1} {(_rafts[p].finished ? $"{_rafts[p].time:0.0} s" : $"{_rafts[p].z:0} m")}, gates {_rafts[p].gates} (missed {_rafts[p].missed}), hits {_rafts[p].hits}, strokes {_rafts[p].strokes}"));
            bool ok = true;
            for (int p = 0; p < PlayerCount; p++) ok &= _rafts[p].z > 80f && _rafts[p].hits <= 14 && _rafts[p].strokes >= 5;
            return ok;
        }
    }
}
