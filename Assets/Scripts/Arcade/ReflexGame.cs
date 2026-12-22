using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Brzi refleksi: free-standing obstacles fly at the player with a countdown above them (3, 2, 1). At zero the
    /// obstacle reaches the player, the pose is frozen and checked: does any part of the body touch it? A high bar
    /// (duck), a pillar (move aside), a low block under one foot (lift that leg), a mix of two (move and duck) and
    /// danger zones (find the one safe gap). The time to react shrinks from five seconds to one and a half.
    /// A clean pass is the most points, a light touch fewer, a big overlap loses points; clearing only at the last
    /// moment costs a little, clearing early earns a little. For two, each player has a lane and the same obstacles.
    /// </summary>
    public sealed class ReflexGame : ArcadeGame, IBotGame, IBotLegs, IMultiBot
    {
        const float PairX = 1.35f, StartZ = 11f, Depth = 0.25f, Check = 0.2f, After = 0.9f;
        const int Count = 16;
        const string RankKey = "reflex.best";

        public enum Kind { High, Pillar, Low, Mix, Zones }

        /// <summary>One obstacle: boxes in the player's lane (x from the player's home spot, y from the floor).</summary>
        sealed class Plan
        {
            public Kind kind;
            public readonly List<Rect> parts = new List<Rect>();
            public float time;
            /// <summary>For the bot: where to stand (lane x), whether to duck, which foot to lift (-1 none).</summary>
            public float safeX;
            public bool duck;
            public int foot = -1;
        }

        sealed class Lane
        {
            public float home, standHead = 1.62f, laneX;
            public Transform root;
            public TextMesh count;
            public readonly float[] cleared = { -1f };
            public float overlapSum;
            public int samples, perfect, touches, hits, late, early;
            public bool seen;
            public float tintTime;
        }

        protected override bool ScoreRival => true;
        protected override string Title => "BRZI REFLEKSI";
        protected override bool TwoPlayers => true;
        protected override string HowTo =>
            "Prepreke lete prema tebi, a iznad njih odbrojavanje 3-2-1.\nNa nulu se ne smiješ dodirivati prepreku: sagni se, makni se u stranu ili digni nogu!\nŠto ranije se makneš, to bolje. Vrijeme je sve kraće.";
        protected override Color Accent => Look.Orange;
        protected override float RoundSeconds => 110f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Garden);

        readonly Lane[] _lanes = { new Lane(), new Lane() };
        Plan _plan;
        int _index;
        float _left, _wait, _check;
        bool _checking, _judged;
        Material _barrier, _zone, _zoneFloor, _white;
        Text _call;

        public int Judged { get; private set; }

        float LaneX(int p) => PlayerCount > 1 ? (p == 0 ? -PairX : PairX) : 0f;

        protected override void Build()
        {
            _barrier = Outdoor.Painted(Stripes(), Color.white, 0.35f);
            _white = Outdoor.Paint(new Color(0.96f, 0.96f, 0.94f), 0.4f);
            _zone = Outdoor.Glass(new Color(1f, 0.3f, 0.2f), 0.45f, 0.6f);
            _zoneFloor = Outdoor.Paint(new Color(0.95f, 0.32f, 0.22f), 0.3f);
            _call = Look.Text(ScreenRoot, "", 64, Color.white);
            var outline = _call.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.05f, 0.22f, 0.18f, 0.9f);
            outline.effectDistance = new Vector2(3f, -3f);
            UiKit.Place(_call.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -240f), new Vector2(1200f, 90f));
            Cameras();
        }

        void Cameras()
        {
            if (PlayerCount > 1) PlaceCamera(new Vector3(0f, 2.1f, -5f), new Vector3(0f, 1.15f, 3f));
            else PlaceCamera(new Vector3(0f, 1.75f, -3.9f), new Vector3(0f, 1.15f, 3f));
        }

        protected override void OnPlayersChosen() => Cameras();

        protected override void OnRoundStart()
        {
            _index = 0;
            Judged = 0;
            for (int p = 0; p < 2; p++)
            {
                var lane = _lanes[p];
                lane.perfect = lane.touches = lane.hits = lane.late = lane.early = 0;
                lane.laneX = LaneX(p);
                // The spot and the height the player stands at now are home: obstacles are placed from them.
                var body = BodyOf(p);
                if (body != null && body.Visible)
                {
                    lane.home = body.Hips.x;
                    lane.standHead = Mathf.Clamp(body.Head.y, 1.35f, 1.95f);
                }
            }
            ClearObstacles();
            _wait = 1f;
            _plan = null;
        }

        protected override void OnAnyFrame(float dt)
        {
            for (int p = 0; p < 2; p++)
            {
                var avatar = AvatarOf(p);
                if (avatar == null) continue;
                // The character stands where the player stands in the lane: stepping aside moves it aside.
                avatar.offset = new Vector3(_lanes[p].laneX - _lanes[p].home, 0f, 0f);
                if (avatar.character != null && _lanes[p].tintTime > 0f)
                {
                    _lanes[p].tintTime -= dt;
                    if (_lanes[p].tintTime <= 0f) avatar.character.tint = Color.clear;
                }
            }
        }

        protected override void OnPlay(float dt)
        {
            if (_plan == null)
            {
                _wait -= dt;
                if (_wait > 0f) return;
                if (_index >= Count)
                {
                    FinishRound();
                    return;
                }
                NewObstacle();
                return;
            }
            float before = _left;
            _left -= dt;
            float k = 1f - Mathf.Max(_left, 0f) / _plan.time;
            // Glides in, slowing as it comes near, then reaches the player at zero.
            float z = _left > 0f ? Mathf.Lerp(StartZ, 0.6f, 1f - (1f - k) * (1f - k)) - (_left < 0.25f ? (0.25f - _left) / 0.25f * 0.6f : 0f)
                : -(-_left) * 6f;
            for (int p = 0; p < PlayerCount; p++)
            {
                var lane = _lanes[p];
                if (lane.root == null) continue;
                lane.root.position = new Vector3(lane.laneX, 0f, z);
                int shown = Mathf.CeilToInt(_left);
                lane.count.text = _left > 0f ? shown.ToString() : "";
                lane.count.color = _left < 1f ? Look.Coral : _left < 2f ? Look.Orange : Color.white;
                // While it comes, follow whether the player is already clear, and since when.
                if (_left > 0f)
                {
                    float overlap = Overlap(p);
                    if (overlap > 0.001f) lane.cleared[0] = -1f;
                    else if (lane.cleared[0] < 0f) lane.cleared[0] = _left;
                }
            }
            if (Mathf.CeilToInt(before) != Mathf.CeilToInt(_left) && _left > 0f) ArcadeSfx.Play(ArcadeSfx.Tick, 0.5f, _left < 1f ? 1.5f : 1f);
            if (_left <= 0f && !_checking && !_judged)
            {
                _checking = true;
                _check = 0f;
                ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.8f, 1.2f);
                for (int p = 0; p < PlayerCount; p++)
                {
                    _lanes[p].overlapSum = 0f;
                    _lanes[p].samples = 0;
                    _lanes[p].seen = false;
                }
            }
            if (_checking)
            {
                // The frozen pose: a short hold, averaged, so one shaky frame does not decide.
                _check += dt;
                for (int p = 0; p < PlayerCount; p++)
                {
                    if (!BodyOf(p).Visible) continue;
                    _lanes[p].overlapSum += Overlap(p);
                    _lanes[p].samples++;
                    _lanes[p].seen = true;
                }
                if (_check >= Check)
                {
                    _checking = false;
                    _judged = true;
                    for (int p = 0; p < PlayerCount; p++) Judge(p);
                    Judged++;
                }
            }
            if (_judged && _left < -After)
            {
                ClearObstacles();
                _plan = null;
                _wait = Mathf.Lerp(0.8f, 0.4f, _index / (float)Count);
                _call.text = "";
            }
        }

        // ---------- Obstacles ----------

        static float TimeFor(int index)
        {
            // 5 s for the first four, then down to 3 s, then to 1.5 s by the end.
            float t = index < 4 ? 5f : index < 8 ? Mathf.Lerp(4.2f, 3f, (index - 4) / 3f) : Mathf.Lerp(2.6f, 1.5f, (index - 8) / (float)(Count - 9));
            return t / Mathf.Sqrt(Prefs.Pace);
        }

        Kind NextKind()
        {
            // The first ones teach one move each; then all mixed, never the same twice in a row.
            if (_index < 3) return new[] { Kind.High, Kind.Pillar, Kind.Low }[_index];
            Kind kind;
            do kind = (Kind)Random.Range(0, 5);
            while (_plan != null && kind == _plan.kind || _index < 6 && kind == Kind.Mix);
            return kind;
        }

        Kind _lastKind = (Kind)(-1);

        void NewObstacle()
        {
            var kind = NextKind();
            if (kind == _lastKind) kind = (Kind)(((int)kind + 1) % 5);
            _lastKind = kind;
            float head = PlayerCount > 1 ? Mathf.Min(_lanes[0].standHead, _lanes[1].standHead) : _lanes[0].standHead;
            var plan = new Plan { kind = kind, time = TimeFor(_index) };
            float side = Random.value < 0.5f ? -1f : 1f;
            switch (kind)
            {
                case Kind.High:
                    // A bar at head height: the head must come down about 40 cm.
                    plan.parts.Add(new Rect(-1.3f, head - 0.3f, 2.6f, 2.6f - head + 0.3f));
                    plan.duck = true;
                    plan.safeX = 0f;
                    break;
                case Kind.Pillar:
                    // A pillar where the player stands; either side is free.
                    float c = Random.Range(-0.2f, 0.2f);
                    plan.parts.Add(new Rect(c - 0.35f, 0f, 0.7f, 2.5f));
                    plan.safeX = c + (c > 0f ? -0.85f : 0.85f);
                    break;
                case Kind.Low:
                    // A block under one foot: lift that leg.
                    plan.foot = side < 0f ? 0 : 1;
                    plan.parts.Add(new Rect(side * 0.16f - 0.17f, 0f, 0.34f, 0.32f));
                    plan.safeX = 0f;
                    break;
                case Kind.Mix:
                    // A pillar on one half and a bar on the other: go to the bar's side and duck under it.
                    plan.parts.Add(side < 0f ? new Rect(-1.3f, 0f, 1.2f, 2.5f) : new Rect(0.1f, 0f, 1.2f, 2.5f));
                    plan.parts.Add(side < 0f ? new Rect(-0.1f, head - 0.3f, 1.4f, 2.6f - head + 0.3f) : new Rect(-1.3f, head - 0.3f, 1.4f, 2.6f - head + 0.3f));
                    plan.duck = true;
                    plan.safeX = -side * 0.65f;
                    break;
                default:
                    // Three zones, two dangerous: stand in the safe one.
                    int safe = Random.Range(0, 3);
                    if (safe == 1 && Random.value < 0.6f) safe = Random.value < 0.5f ? 0 : 2;
                    for (int z = 0; z < 3; z++)
                        if (z != safe) plan.parts.Add(new Rect(-1.35f + z * 0.9f, 0f, 0.9f, 2.5f));
                    plan.safeX = -0.9f + safe * 0.9f;
                    break;
            }
            _plan = plan;
            _left = plan.time;
            _checking = _judged = false;
            _index++;
            for (int p = 0; p < PlayerCount; p++) BuildObstacle(p, plan);
            _call.text = Call(kind);
            ArcadeSfx.Play(ArcadeSfx.Pop, 0.5f, 0.8f);
        }

        static string Call(Kind kind) => kind switch
        {
            Kind.High => "SAGNI SE!",
            Kind.Pillar => "MAKNI SE U STRANU!",
            Kind.Low => "DIGNI NOGU!",
            Kind.Mix => "U STRANU I SAGNI SE!",
            _ => "STANI NA SIGURNO MJESTO!",
        };

        void BuildObstacle(int p, Plan plan)
        {
            var lane = _lanes[p];
            lane.cleared[0] = -1f;
            lane.root = new GameObject("Obstacle " + (p + 1)).transform;
            lane.root.SetParent(transform, false);
            lane.root.position = new Vector3(lane.laneX, 0f, StartZ);
            foreach (var r in plan.parts)
            {
                if (plan.kind == Kind.Zones)
                {
                    // A see-through red curtain with a red tile on the floor and a white frame on top.
                    Outdoor.Solid("Curtain", Neon.Cube, _zone, lane.root, new Vector3(r.center.x, r.center.y, 0f), new Vector3(r.width - 0.04f, r.height, 0.04f), null, false);
                    Outdoor.Solid("Tile", Neon.Cube, _zoneFloor, lane.root, new Vector3(r.center.x, 0.01f, 0f), new Vector3(r.width - 0.04f, 0.02f, 0.9f), null, false);
                    Outdoor.Solid("Frame", Neon.Cube, _white, lane.root, new Vector3(r.center.x, r.yMax, 0f), new Vector3(r.width, 0.06f, 0.08f), null, false);
                    continue;
                }
                Outdoor.Solid("Block", Neon.Cube, _barrier, lane.root, new Vector3(r.center.x, r.center.y, 0f), new Vector3(r.width, r.height, Depth), null, true);
                // Free-standing: a bar in the air stands on two white posts at its ends.
                if (r.yMin > 0.5f)
                    foreach (float x in new[] { r.xMin + 0.06f, r.xMax - 0.06f })
                        Outdoor.Solid("Post", Neon.Cylinder, _white, lane.root, new Vector3(x, r.yMin * 0.5f, 0f), new Vector3(0.07f, r.yMin * 0.5f, 0.07f), null, false);
            }
            var count = new GameObject("Count").AddComponent<TextMesh>();
            count.transform.SetParent(lane.root, false);
            count.transform.localPosition = new Vector3(0f, 2.9f, 0f);
            count.font = Look.Heavy;
            count.GetComponent<MeshRenderer>().sharedMaterial = Look.Heavy.material;
            count.fontSize = 96;
            count.characterSize = 0.07f;
            count.anchor = TextAnchor.MiddleCenter;
            lane.count = count;
        }

        void ClearObstacles()
        {
            foreach (var lane in _lanes)
                if (lane.root != null)
                {
                    Destroy(lane.root.gameObject);
                    lane.root = null;
                }
        }

        // ---------- The body against the obstacle ----------

        static readonly (int a, int b, float radius)[] Segments =
        {
            (BodySpace.Nose, BodySpace.Nose, 0.12f),
            (BodySpace.LeftShoulder, BodySpace.RightShoulder, 0.08f),
            (BodySpace.LeftShoulder, BodySpace.LeftHip, 0.1f), (BodySpace.RightShoulder, BodySpace.RightHip, 0.1f),
            (BodySpace.LeftShoulder, BodySpace.LeftElbow, 0.04f), (BodySpace.LeftElbow, BodySpace.LeftWrist, 0.035f),
            (BodySpace.RightShoulder, BodySpace.RightElbow, 0.04f), (BodySpace.RightElbow, BodySpace.RightWrist, 0.035f),
            (BodySpace.LeftHip, BodySpace.LeftKnee, 0.07f), (BodySpace.LeftKnee, BodySpace.LeftAnkle, 0.055f),
            (BodySpace.RightHip, BodySpace.RightKnee, 0.07f), (BodySpace.RightKnee, BodySpace.RightAnkle, 0.055f),
            (BodySpace.LeftAnkle, BodySpace.LeftFoot, 0.05f), (BodySpace.RightAnkle, BodySpace.RightFoot, 0.05f),
        };

        /// <summary>The share of the body inside the obstacle: points along each body part, each part as a capsule.</summary>
        readonly string[] _touched = new string[2];

        float Overlap(int p)
        {
            var body = BodyOf(p);
            if (_plan == null || body == null || !body.Visible) return 0f;
            float home = _lanes[p].home;
            int inside = 0, total = 0;
            const int Steps = 5;
            foreach (var (a, b, radius) in Segments)
            {
                Vector3 from = body.Joint(a), to = body.Joint(b);
                if (a == BodySpace.Nose) from = to = body.Head;
                for (int i = 0; i < Steps; i++)
                {
                    Vector3 point = Vector3.Lerp(from, to, i / (float)(Steps - 1));
                    var at = new Vector2(point.x - home, point.y);
                    total++;
                    foreach (var r in _plan.parts)
                        if (at.x > r.xMin - radius && at.x < r.xMax + radius && at.y > r.yMin - radius && at.y < r.yMax + radius)
                        {
                            inside++;
                            _touched[p] = $"{a}-{b} at ({at.x:0.00}, {at.y:0.00})";
                            break;
                        }
                    if (a == b) break;
                }
            }
            return total > 0 ? inside / (float)total : 0f;
        }

        void Judge(int p)
        {
            var lane = _lanes[p];
            Vector3 at = new Vector3(lane.laneX, 2.2f, 0.6f);
            var color = PlayerCount > 1 ? PlayersView.Colors[p] : Look.Yellow;
            if (!lane.seen)
            {
                Popup("NISAM TE VIDIO", at, Look.Coral, 50, 1f);
                return;
            }
            float overlap = lane.overlapSum / Mathf.Max(1, lane.samples);
            float clearedAt = lane.cleared[0];
            string timing = "";
            int bonus = 0;
            if (overlap < 0.001f)
            {
                lane.perfect++;
                // Early: clear with more than half the time left; late: only in the last third of a second.
                if (clearedAt > _plan.time * 0.5f) { bonus = 20; timing = " BRZO!"; lane.early++; }
                else if (clearedAt >= 0f && clearedAt < 0.35f) { bonus = -20; timing = " KASNO"; lane.late++; }
                int points = 100 + bonus;
                AddCombo(p);
                points += 5 * Mathf.Min(ComboOf(p) - 1, 10);
                AddScore(p, points, at, color, $"SAVRŠENO!{timing} +{points}");
                Tint(p, new Color(0.3f, 0.9f, 0.4f, 0.6f));
                Burst(at + Vector3.down * 0.8f, color, 30, 3f);
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.6f);
            }
            else if (overlap < 0.1f)
            {
                lane.touches++;
                AddScore(p, 50, at, Look.Orange, "OKRZNUO +50");
                Tint(p, new Color(1f, 0.8f, 0.2f, 0.5f));
                ArcadeSfx.Play(ArcadeSfx.Pop, 0.6f);
            }
            else if (overlap < 0.3f)
            {
                lane.touches++;
                BreakCombo(p);
                AddScore(p, 15, at, Look.Orange, "DODIR +15");
                Tint(p, new Color(1f, 0.6f, 0.2f, 0.6f));
                ArcadeSfx.Play(ArcadeSfx.Thud, 0.5f);
            }
            else
            {
                lane.hits++;
                BreakCombo(p);
                AddScore(p, -40, at, Look.Coral, "UDAR! -40");
                Tint(p, new Color(1f, 0.25f, 0.2f, 0.7f));
                Shake(0.06f);
                FlashScreen(Look.Coral, 0.25f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.7f);
            }
            FileLog.Write($"[Reflex] P{p + 1} {_plan.kind} in {_plan.time:0.0} s: overlap {overlap:0.00}{(overlap > 0f ? $" (last touch: joints {_touched[p]}, head height at start {_lanes[p].standHead:0.00})" : "")}, clear from {clearedAt:0.00} s before");
        }

        void Tint(int p, Color color)
        {
            var avatar = AvatarOf(p);
            if (avatar == null || avatar.character == null) return;
            avatar.character.tint = color;
            _lanes[p].tintTime = 0.7f;
        }

        protected override void OnRoundEnd()
        {
            ClearObstacles();
            _plan = null;
            _call.text = "";
        }

        /// <summary>A rank from the share of clean passes.</summary>
        string Rank(int p)
        {
            float share = Judged > 0 ? _lanes[p].perfect / (float)Judged : 0f;
            return share >= 0.85f ? "MUNJEVIT" : share >= 0.65f ? "BRZ KAO MAČKA" : share >= 0.4f ? "SOLIDNI REFLEKSI" : "POČETNIK";
        }

        protected override string ResultText(bool record, int best)
        {
            var lane = _lanes[0];
            return $"{FinalScore}|{Rank(0)}  ·  čisto {lane.perfect}/{Judged}, rano {lane.early}, kasno {lane.late}, udarci {lane.hits}" +
                   (record ? "  ·  NOVI REKORD!" : $"  ·  Rekord: {best}");
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") +
                   $"|{NameOf(0)}: {PlayerScores[0]} ({Rank(0)}, čisto {_lanes[0].perfect}/{Judged})\n{NameOf(1)}: {PlayerScores[1]} ({Rank(1)}, čisto {_lanes[1].perfect}/{Judged})";
        }

        static Texture2D _stripes;

        /// <summary>Orange and white diagonal stripes, like a road barrier.</summary>
        static Texture2D Stripes()
        {
            if (_stripes != null) return _stripes;
            const int size = 128;
            _stripes = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[size * size];
            var orange = new Color(1f, 0.5f, 0.15f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = ((x + y) / 32) % 2 == 0 ? orange : new Color(0.98f, 0.97f, 0.94f);
            _stripes.SetPixels32(pixels);
            _stripes.Apply(true);
            _stripes.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _stripes;
        }

        // ---------- The simulated players: react after a moment, then back home ----------

        bool Reacting => _plan != null && (_left < _plan.time * 0.6f) && _left > -0.4f;

        float? Step(int p)
        {
            if (!Reacting) return _lanes[p].home;
            return _lanes[p].home + _plan.safeX;
        }

        // Ducks only near the end: a long squat slowly becomes the new standing height (see BodySpace).
        float Lift() => Reacting && _plan.duck && _left < 1.3f ? -0.55f : 0f;

        Vector3? Leg(int side) =>
            Reacting && _plan.foot == side ? new Vector3(side == 0 ? 0.05f : -0.05f, -0.2f, -0.98f) : (Vector3?)null;

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => Step(0);
        public float BotLift() => Lift();
        public Vector3? BotLeg(int side) => Leg(side);

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = p == 0 ? Body : PlayerCount > 1 ? Body2 : null;
                if (body == null) continue;
                BotDriver.Drive(simulators[p], side => null, Step(p), Lift(), Leg);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}, obstacles {Judged}: " + string.Join("; ", System.Array.ConvertAll(new[] { 0, 1 }, p =>
                p < PlayerCount ? $"P{p + 1} clean {_lanes[p].perfect}, touches {_lanes[p].touches}, hits {_lanes[p].hits}, early {_lanes[p].early}, late {_lanes[p].late}" : "")).TrimEnd(' ', ';');
            bool ok = Judged >= 8;
            for (int p = 0; p < PlayerCount; p++) ok &= _lanes[p].perfect + _lanes[p].touches >= Judged * 0.7f && _lanes[p].hits <= Judged * 0.2f;
            return ok;
        }
    }
}
