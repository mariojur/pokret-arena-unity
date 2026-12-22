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

        enum Kind { Rock, Log, Star }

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
            public int stars, hits, strokes;
            public bool finished;
            public readonly float[] ready = new float[2];
        }

        protected override bool ScoreRival => true;
        protected override string Title => "RIJEKA";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override string HowTo =>
            "Nagni se (ili zakorači) lijevo i desno da upravljaš splavom.\nZaveslaj rukom prema dolje i natrag za brzinu!\nIzbjegni stijene i balvane. Veslaj snažno, utrka je do cilja!";
        protected override Color Accent => Look.TealBright;
        protected override float RoundSeconds => 90f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Park);

        readonly Raft[] _rafts = { new Raft(), new Raft() };
        readonly List<Thing> _things = new List<Thing>();
        Transform _world, _water;
        Material _waterMaterial, _rock, _wood, _star, _buoy;
        float _follow, _overWait;
        bool _over;
        Text _info;

        /// <summary>The river bends: its middle at a distance.</summary>
        static float Bend(float z) => Mathf.Sin(z * 0.035f) * 2.2f + Mathf.Sin(z * 0.011f + 1f) * 1.4f;

        float Half(int p) => PlayerCount > 1 ? (p == 0 ? -Width * 0.25f : Width * 0.25f) : 0f;
        float Room => PlayerCount > 1 ? Width * 0.25f - 0.6f : Width * 0.5f - 0.8f;

        // Round cartoon trees, reeds and flowering bushes along both banks, combined into a few
        // batches that move with the world.
        void BuildWoods(float half, float end)
        {
            var woods = new GameObject("Woods");
            woods.transform.SetParent(_water, false);
            var t = woods.transform;
            var trunk = Outdoor.Paint(new Color(0.42f, 0.28f, 0.17f), 0.1f);
            Material[] leaves =
            {
                Outdoor.Paint(new Color(0.22f, 0.58f, 0.24f), 0.15f),
                Outdoor.Paint(new Color(0.36f, 0.7f, 0.26f), 0.15f),
                Outdoor.Paint(new Color(0.16f, 0.48f, 0.3f), 0.15f),
            };
            var reed = Outdoor.Paint(new Color(0.55f, 0.66f, 0.3f), 0.1f);
            Material[] blossoms = { Outdoor.Paint(new Color(1f, 0.55f, 0.65f), 0.2f), Outdoor.Paint(new Color(1f, 0.85f, 0.3f), 0.2f), Outdoor.Paint(Color.white, 0.2f) };
            var random = new System.Random(17);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            for (float z = -6f; z < end; z += R(5f, 8f))
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = Bend(z) + side * (half + R(2.2f, 4.4f));
                    float h = R(2.4f, 4.2f);
                    var at = new Vector3(x, 0f, z + R(-1.5f, 1.5f));
                    Outdoor.Solid("Trunk", Neon.Cylinder, trunk, t, at + Vector3.up * h * 0.3f, new Vector3(0.28f, h * 0.3f, 0.28f));
                    var leaf = leaves[random.Next(leaves.Length)];
                    float crown = h * R(0.42f, 0.55f);
                    Outdoor.Solid("Crown", Neon.Sphere, leaf, t, at + Vector3.up * (h * 0.68f), new Vector3(crown * 1.5f, crown * 1.3f, crown * 1.5f));
                    Outdoor.Solid("Crown", Neon.Sphere, leaf, t, at + new Vector3(side * crown * 0.35f, h * 0.86f, R(-0.3f, 0.3f)), Vector3.one * crown, null, false);
                    // Reeds at the water's edge, a flowering bush between the trees.
                    float rz = z + R(2f, 3.5f);
                    for (int k = 0; k < 3; k++)
                        Outdoor.Solid("Reed", Neon.Cylinder, reed, t, new Vector3(Bend(rz) + side * (half + 0.35f + k * 0.12f), 0.35f, rz + k * 0.18f), new Vector3(0.05f, 0.35f + k * 0.08f, 0.05f), Quaternion.Euler(R(-12f, 12f), 0f, side * R(4f, 14f)), false);
                    if (random.NextDouble() < 0.5)
                    {
                        var bush = new Vector3(Bend(rz) + side * (half + R(1.3f, 2f)), 0.3f, rz);
                        Outdoor.Solid("Bush", Neon.Sphere, leaves[1], t, bush, new Vector3(0.9f, 0.65f, 0.9f), null, false);
                        for (int b = 0; b < 5; b++)
                        {
                            float a = b * 1.26f;
                            Outdoor.Solid("Blossom", Neon.Sphere, blossoms[(b + (int)Mathf.Abs(z)) % blossoms.Length], t, bush + new Vector3(Mathf.Cos(a) * 0.32f, 0.2f + (b % 2) * 0.08f, Mathf.Sin(a) * 0.32f), Vector3.one * 0.15f, null, false);
                        }
                    }
                }
            CrowdMotion.Batch(woods);
        }

        protected override void Build()
        {
            _world = Stage.transform;
            _waterMaterial = Scenery.Water(new Color(0.14f, 0.52f, 0.5f), new Color(0.04f, 0.3f, 0.34f), new Vector2(0f, 60f), new Vector2(0.03f, 0.6f), 0.42f, 0.05f);
            _rock = Scenery.StoneMaterial;
            _wood = Outdoor.Paint(new Color(0.5f, 0.34f, 0.2f), 0.25f);
            _star = Outdoor.Paint(new Color(1f, 0.82f, 0.2f), 0.7f, true);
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
            BuildWoods(half, end);
            // The park's stands were placed for the open games; the river bends past some of them
            // so close that the raft would sail through the seats: leave those out here.
            foreach (var stand in _world.GetComponentsInChildren<Transform>(true))
            {
                if (stand.name != "Bleachers") continue;
                Vector3 at = _world.InverseTransformPoint(stand.position);
                if (Mathf.Abs(at.x - Bend(at.z)) < half + 6.5f) stand.gameObject.SetActive(false);
            }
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
                r.stars = r.hits = r.strokes = 0;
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
                FileLog.Write($"[River] P{p + 1} finished in {r.time:0.0} s, stars {r.stars}, hits {r.hits}, strokes {r.strokes}");
            }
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
                if (thing.kind == Kind.Star) { if (star == null) star = thing; }
                else if (danger == null) danger = thing;
            }
            if (star != null && (danger == null || star.at.z < danger.at.z || Mathf.Abs(star.at.x - danger.at.x) > 1.4f)) goal = star.at.x;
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
                $"P{p + 1} {(_rafts[p].finished ? $"{_rafts[p].time:0.0} s" : $"{_rafts[p].z:0} m")}, stars {_rafts[p].stars}, hits {_rafts[p].hits}, strokes {_rafts[p].strokes}"));
            bool ok = true;
            for (int p = 0; p < PlayerCount; p++) ok &= _rafts[p].z > 80f && _rafts[p].hits <= 14 && _rafts[p].strokes >= 5;
            return ok;
        }
    }
}
