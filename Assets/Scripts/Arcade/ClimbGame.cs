using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Penjanje: a race up four walls beside each other to the bell at the top. Reach a hand up to a hold over you,
    /// then pull it down: the climber goes up as far as the hand came down. Holds lie to the left and right, so the
    /// player has to reach for them. Gold holds pull twice as far, brown ones crumble when held too long, and a stone
    /// from above sends whoever it hits down a little. Alone against three rivals; two players each on their half.
    /// </summary>
    public sealed class ClimbGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float Top = 16f, Apart = 3.2f, Gain = 1.2f, Reach = 0.26f, MostPull = 0.7f, Crumble = 1.1f, Fastest = 1.25f;
        const int Climbers = 4;

        protected override string Title => "PENJANJE";
        protected override bool TwoPlayers => true;
        protected override bool Timed => false;
        protected override float RoundSeconds => 600f;
        protected override string HowTo =>
            "Utrka do zvona na vrhu!\nDigni ruku do hvatišta iznad sebe, pa je povuci dolje: penješ se koliko si povukao.\nZlatna hvatišta vuku duplo, smeđa se mrve. Pazi na kamenje odozgo!";
        protected override string RivalLine => $"{Rivals.Name("Penjanje", true)} i društvo  ·  {Rivals.Line("Penjanje")}";
        protected override Color Accent => Look.Coral;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Cliff);

        enum Hold { Plain, Gold, Brown }

        sealed class Grip
        {
            public Vector2 at; // x from the wall's middle, height
            public Hold kind;
            public Transform t;
            public bool gone;
        }

        sealed class Climber
        {
            public int player = -1, index;
            public string name;
            public float x, height, shown, rise, slip, finished = -1f, wait, stoneAt = -9f;
            public PoseCharacter person;
            public BodySpace body;
            public readonly List<Grip> grips = new List<Grip>();
            // A hand on a hold: where it took it, and since when.
            public readonly Grip[] held = new Grip[2];
            public readonly float[] from = new float[2], since = new float[2], got = new float[2];
            public int pulls, golds, falls, place;
            public float home;
            public bool placed;
            // The computer.
            public float skill, next;
            public int hand;
            public Puppet puppet;
            public Vector3 reach;
            public bool Human => player >= 0;
        }

        readonly Climber[] _climbers = new Climber[Climbers];
        readonly PoseCharacter[] _rivals = new PoseCharacter[3];
        PoseCharacter[] _people;
        SplitScreen _split;
        Material _plain, _gold, _brown, _ring;
        readonly Transform[] _rings = new Transform[4];
        readonly List<(Transform t, int lane, float y, float speed)> _stones = new List<(Transform, int, float, float)>();
        readonly Text[] _place = new Text[2], _info = new Text[2];
        Image[] _bars;
        float _clock, _overAt = -1f, _stoneClock;
        string _rivalNote = "";

        public bool Versus { get; private set; }
        static float LaneX(int i) => (i - (Climbers - 1) * 0.5f) * Apart;

        protected override void Build()
        {
            _people = new[] { Avatar.character, Avatar2 != null ? Avatar2.character : null };
            Avatar.enabled = false;
            if (Avatar2 != null) Avatar2.enabled = false;
            for (int i = 0; i < 3; i++) _rivals[i] = TakeCharacter("Opponent " + (i + 1));
            _plain = Outdoor.Paint(new Color(0.2f, 0.55f, 0.85f), 0.4f);
            _gold = Outdoor.Paint(new Color(1f, 0.78f, 0.18f), 0.85f);
            _brown = Outdoor.Paint(new Color(0.5f, 0.33f, 0.2f), 0.1f);
            _ring = Neon.Fade(new Color(1f, 1f, 1f, 0.85f), Texture2D.whiteTexture);
            Wall();
            for (int i = 0; i < Climbers; i++) _climbers[i] = new Climber { index = i, x = LaneX(i), puppet = new Puppet() };
            for (int i = 0; i < 4; i++)
            {
                _rings[i] = Neon.Shape("Reach", Neon.ThinRing, _ring, transform).transform;
                _rings[i].gameObject.SetActive(false);
            }
            _split = new SplitScreen(ScreenRoot, Stage.View, true);
            Screen_();
            Seat(false);
        }

        /// <summary>The climbing wall: grey panels with a coloured frame, the bell at the top, mats below.</summary>
        void Wall()
        {
            var panel = Outdoor.Painted(Scenery.Texture("Wall Panel", 128, 128, (u, v) =>
            {
                float grain = Mathf.PerlinNoise(u * 30f, v * 30f) * 0.08f, seam = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)) < 0.012f ? 0.75f : 1f;
                float bolt = ((new Vector2(u, v) * 4f) - new Vector2(Mathf.Floor(u * 4f) + 0.5f, Mathf.Floor(v * 4f) + 0.5f)).magnitude < 0.07f ? 0.6f : 1f;
                return new Color(0.82f + grain, 0.83f + grain, 0.85f + grain) * seam * bolt;
            }), Color.white, 0.15f);
            panel.SetTextureScale("_BaseMap", new Vector2(Apart * 0.8f, (Top + 3f) * 0.8f));
            var frame = Outdoor.Paint(new Color(0.96f, 0.45f, 0.2f), 0.4f);
            var dark = Outdoor.Paint(new Color(0.15f, 0.2f, 0.25f), 0.3f);
            var mat = Outdoor.Paint(new Color(0.14f, 0.45f, 0.5f), 0.2f);
            float width = Climbers * Apart;
            var wall = new GameObject("Walls").transform;
            wall.SetParent(transform, false);
            for (int i = 0; i < Climbers; i++)
            {
                Outdoor.Solid("Wall", Neon.Cube, panel, wall, new Vector3(LaneX(i), (Top + 3f) * 0.5f, 0.45f), new Vector3(Apart - 0.12f, Top + 3f, 0.3f), null, false);
                Outdoor.Solid("Bell Post", Neon.Cube, dark, wall, new Vector3(LaneX(i), Top + 3.05f, 0.1f), new Vector3(0.12f, 0.12f, 0.6f), null, false);
                Outdoor.Solid("Bell", Outdoor.Cone, _gold, wall, new Vector3(LaneX(i), Top + 2.55f, -0.15f), new Vector3(0.45f, 0.42f, 0.45f));
                Outdoor.Solid("Mat", Neon.Cube, mat, wall, new Vector3(LaneX(i), 0.15f, -1f), new Vector3(Apart - 0.2f, 0.3f, 2.2f));
                // A coloured band every two metres, with its number.
                for (int m = 2; m < Top; m += 2)
                {
                    Outdoor.Solid("Band", Neon.Cube, m % 4 == 0 ? frame : dark, wall, new Vector3(LaneX(i) - Apart * 0.5f + 0.12f, m, 0.29f), new Vector3(0.16f, 0.05f, 0.02f), null, false);
                    var sign = Outdoor.Solid("Metre", Neon.Quad, dark, wall, new Vector3(LaneX(i) - Apart * 0.5f + 0.32f, m, 0.29f), new Vector3(0.34f, 0.22f, 1f), null, false);
                    Arena.Label(sign.transform, m.ToString(), Look.Heavy, 0.02f, Color.white);
                }
            }
            for (int i = 0; i <= Climbers; i++) Outdoor.Solid("Pillar", Neon.Cube, frame, wall, new Vector3(LaneX(i) - Apart * 0.5f, (Top + 3.4f) * 0.5f, 0.35f), new Vector3(0.14f, Top + 3.4f, 0.5f));
            Outdoor.Solid("Top", Neon.Cube, frame, wall, new Vector3(0f, Top + 3.3f, 0.35f), new Vector3(width + 0.2f, 0.35f, 0.6f));
            var banner = Outdoor.Solid("Banner", Neon.Quad, dark, wall, new Vector3(0f, Top + 3.9f, 0.3f), new Vector3(width * 0.7f, 0.9f, 1f), null, false);
            Arena.Label(banner.transform, "POKRET ARENA  ·  ZID PRVAKA", Look.Heavy, 0.08f, new Color(1f, 0.85f, 0.4f));
            StaticBatchingUtility.Combine(wall.gameObject);
            // The stones that fall on whoever is unlucky.
            for (int i = 0; i < 6; i++)
            {
                var stone = Outdoor.Solid("Stone", Scenery.Stone(i), Scenery.StoneMaterial, transform, Vector3.zero, Vector3.one * 0.45f).transform;
                stone.gameObject.SetActive(false);
                _stones.Add((stone, -1, 0f, 0f));
            }
        }

        void Screen_()
        {
            for (int p = 0; p < 2; p++)
            {
                var pill = Look.HudPill(_split.Area(p), "Climb", 24f);
                UiKit.Place(pill.rectTransform, new Vector2(0f, 0f), new Vector2(36f, 96f), new Vector2(400f, 120f));
                _place[p] = Look.Text(pill.transform, "", 74, Color.white, TextAnchor.MiddleLeft);
                UiKit.Place(_place[p].rectTransform, new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(150f, 110f));
                _info[p] = Look.Text(pill.transform, "", 30, Color.white, TextAnchor.MiddleLeft);
                UiKit.Place(_info[p].rectTransform, new Vector2(0f, 0.5f), new Vector2(158f, 0f), new Vector2(240f, 100f));
            }
            // A height bar per climber, in their colours.
            var board = Look.HudPill(ScreenRoot, "Heights", 24f);
            UiKit.Place(board.rectTransform, new Vector2(1f, 0.5f), new Vector2(-30f, 0f), new Vector2(170f, 420f));
            _bars = new Image[Climbers];
            for (int i = 0; i < Climbers; i++)
            {
                var track = Look.Image(board.transform, "Track", Look.Round, new Color(1f, 1f, 1f, 0.18f), true);
                UiKit.Place(track.rectTransform, new Vector2(0f, 0f), new Vector2(22f + i * 36f, 20f), new Vector2(22f, 380f));
                _bars[i] = Look.Image(track.transform, "Height", Look.Round, Color.white, true);
                UiKit.Fill(_bars[i].rectTransform);
                _bars[i].rectTransform.pivot = new Vector2(0.5f, 0f);
            }
        }

        void Seat(bool versus)
        {
            Versus = versus;
            float skill = Rivals.Skill("Penjanje");
            foreach (var r in _rivals) if (r != null) r.gameObject.SetActive(false);
            var colours = new[] { new Color(0.6f, 0.4f, 0.8f), PlayersView.Colors[0], PlayersView.Colors[1], new Color(0.35f, 0.65f, 0.35f) };
            for (int i = 0, rival = 0; i < Climbers; i++)
            {
                var c = _climbers[i];
                c.player = i == 1 ? 0 : i == 2 && versus ? 1 : -1;
                if (c.Human)
                {
                    c.name = NameOf(c.player);
                    c.person = _people[c.player];
                    c.body = BodyOf(c.player);
                }
                else
                {
                    int order = i == 2 ? 0 : i == 0 ? 1 : 2;
                    c.name = Rivals.Other("Penjanje", order, order != 1);
                    c.skill = Mathf.Clamp01(skill - order * 0.12f);
                    c.person = _rivals[order == 1 ? 0 : rival++ == 0 ? 1 : 2];
                    c.body = null;
                }
                if (c.person != null) c.person.gameObject.SetActive(true);
                _bars[i].color = colours[i];
            }
            if (_people[1] != null) _people[1].gameObject.SetActive(versus);
            _split.Set(versus, 52f, 62f);
            foreach (var c in _climbers) Route(c);
        }

        /// <summary>A route of holds for one wall: left and right of the middle in turn, some further out, some special.</summary>
        void Route(Climber c)
        {
            foreach (var g in c.grips) if (g.t != null) Destroy(g.t.gameObject);
            c.grips.Clear();
            var random = new System.Random(c.index * 13 + 5);
            float y = 2.15f;
            for (int k = 0; y < Top + 1.6f; k++)
            {
                float side = k % 2 == 0 ? -1f : 1f, x = side * (0.22f + (float)random.NextDouble() * 0.34f);
                var kind = y > 3.5f && random.NextDouble() < 0.12f ? Hold.Gold : y > 3.5f && random.NextDouble() < 0.12f ? Hold.Brown : Hold.Plain;
                var g = new Grip { at = new Vector2(x, y), kind = kind };
                g.t = Outdoor.Solid("Hold", Scenery.Stone(k + c.index), kind == Hold.Gold ? _gold : kind == Hold.Brown ? _brown : _plain, transform,
                    new Vector3(c.x + x, y, 0.22f), kind == Hold.Gold ? new Vector3(0.24f, 0.2f, 0.2f) : new Vector3(0.2f, 0.17f, 0.16f), Quaternion.Euler(0f, k * 47f, k * 31f)).transform;
                c.grips.Add(g);
                y += 0.42f + (float)random.NextDouble() * 0.2f;
            }
        }

        protected override void OnPlayersChosen()
        {
            HidePlayerScores();
            ShowScorePanel(false);
            Seat(PlayerCount > 1);
        }

        protected override void OnRoundStart()
        {
            _clock = 0f;
            _overAt = -1f;
            _rivalNote = "";
            _stoneClock = 6f;
            foreach (var c in _climbers)
            {
                Route(c);
                c.height = c.shown = c.rise = c.slip = 0f;
                c.finished = -1f;
                c.pulls = c.golds = c.falls = 0;
                c.held[0] = c.held[1] = null;
                c.next = Random.Range(0.4f, 0.9f);
                c.stoneAt = -9f;
                if (c.Human && c.body.Visible) c.home = c.body.Hips.x;
            }
            foreach (var s in _stones) s.t.gameObject.SetActive(false);
            ArcadeSfx.Crowd(0.12f);
            FileLog.Write($"[Climb] {(Versus ? "two players" : "one player")}, wall {Top} m, rivals' skill {Rivals.Skill("Penjanje"):0.00}");
        }

        // ---------- Climbing ----------

        protected override void OnPlay(float dt)
        {
            _clock += dt;
            foreach (var c in _climbers)
            {
                if (c.finished >= 0f) continue;
                if (c.Human) Hands(c, dt);
                else Brain(c, dt);
                // The climb itself is smooth: the height follows the pulls a little after them.
                // Nobody climbs faster than about a metre a second, however fast the hands go.
                float step = Mathf.Min(c.rise, dt * Fastest);
                c.height += step;
                c.rise -= step;
                if (c.slip > 0f)
                {
                    float down = Mathf.Min(c.slip, dt * 6f);
                    c.height = Mathf.Max(0f, c.height - down);
                    c.slip -= down;
                }
                if (c.height >= Top) Ring(c);
            }
            Stones(dt);
            Order();
            bool all = true;
            for (int p = 0; p < (Versus ? 2 : 1); p++) all &= _climbers[p + 1].finished >= 0f;
            int done = 0;
            foreach (var c in _climbers) if (c.finished >= 0f) done++;
            if ((all || done >= 3) && _overAt < 0f) Finish();
            if (_overAt >= 0f && _clock > _overAt) FinishRound();
        }

        /// <summary>The holds within reach of a hand: from shoulder height up to a little over the head's reach.</summary>
        Grip Near(Climber c, Vector3 hand, Vector3 shoulders, out float distance)
        {
            Grip best = null;
            distance = 9f;
            foreach (var g in c.grips)
            {
                if (g.gone || g == c.held[0] || g == c.held[1]) continue;
                // The hold's place against the player's shoulders, as the climber's body is now.
                float up = g.at.y - c.height - 1.35f;
                if (up < 0.1f || up > 0.85f) continue;
                Vector2 want = new Vector2(shoulders.x - c.home + g.at.x, shoulders.y + up);
                float d = (new Vector2(hand.x, hand.y) - want).magnitude;
                if (d < distance) { distance = d; best = g; }
            }
            return best;
        }

        void Hands(Climber c, float dt)
        {
            var body = c.body;
            if (!body.Visible || body.Doubtful) return;
            c.home = Mathf.Lerp(c.home, body.Hips.x, 1f - Mathf.Exp(-dt / 3f));
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = body.Hand(side);
                var held = c.held[side];
                if (held == null)
                {
                    // Up and still near a hold: taken.
                    var g = Near(c, hand, body.Shoulders, out float d);
                    if (g != null && d < Reach && hand.y > body.Head.y - 0.05f && body.HandSpeed(side).magnitude < 1.6f)
                    {
                        c.held[side] = g;
                        c.from[side] = hand.y;
                        c.since[side] = 0f;
                        c.got[side] = 0f;
                        ArcadeSfx.Play(ArcadeSfx.Click, 0.6f, 1.3f);
                    }
                    continue;
                }
                c.since[side] += dt;
                // Pulling down: the climber goes up by as much, gold twice; let go at the hips or when the hand comes up again.
                float pulled = c.from[side] - hand.y;
                if (pulled > 0.04f)
                {
                    // One hold lifts the climber at most so far: then the other hand must find the next one.
                    float most = MostPull * (held.kind == Hold.Gold ? 2f : 1f);
                    float up = Mathf.Min(pulled * Gain * (held.kind == Hold.Gold ? 2f : 1f), most - c.got[side]);
                    c.got[side] += up;
                    c.rise += up;
                    c.from[side] = hand.y;
                }
                if (held.kind == Hold.Brown && c.since[side] > Crumble) { Break(c, held); c.held[side] = null; continue; }
                if (hand.y < body.Hips.y + 0.15f || hand.y > c.from[side] + 0.18f || pulled < -0.25f)
                {
                    Release(c, side);
                    continue;
                }
                // The hold is below the hips now: that hand must find a new one.
                if (held.at.y < c.height + 0.9f) Release(c, side);
            }
        }

        void Release(Climber c, int side)
        {
            var g = c.held[side];
            c.held[side] = null;
            if (g == null) return;
            c.pulls++;
            if (g.kind == Hold.Gold)
            {
                c.golds++;
                g.gone = true;
                g.t.gameObject.SetActive(false);
                if (c.Human) { AddPoints(c.player, 40); _split.Call(c.player, "ZLATNO! x2", Look.Yellow, 0.8f, 60); ArcadeSfx.Play(ArcadeSfx.Chime, 0.7f); }
            }
        }

        void Break(Climber c, Grip g)
        {
            g.gone = true;
            g.t.gameObject.SetActive(false);
            c.slip += 0.9f;
            c.falls++;
            Sparks.Burst(new Vector3(c.x + g.at.x, g.at.y, 0.1f), new Color(0.55f, 0.4f, 0.28f), 20, 2.4f, 0.07f);
            if (!c.Human) return;
            _split.Call(c.player, "SMRVILO SE!", Look.Coral, 1f, 60);
            ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
            Shake(0.08f);
        }

        void Brain(Climber c, float dt)
        {
            c.next -= dt;
            if (c.next > 0f) return;
            // A pull every so often; the weaker ones rest and miss more.
            c.next = Mathf.Lerp(1.15f, 0.68f, c.skill) * Random.Range(0.85f, 1.25f);
            if (Random.value < Mathf.Lerp(0.16f, 0.03f, c.skill)) { c.next += 0.7f; return; }
            Grip g = null;
            foreach (var grip in c.grips) if (!grip.gone && grip.at.y > c.height + 1.45f) { g = grip; break; }
            float nearest = Me(0).height;
            if (Versus && Mathf.Abs(Me(1).height - c.height) < Mathf.Abs(nearest - c.height)) nearest = Me(1).height;
            float keep = 1f + Mathf.Clamp((nearest - c.height) / 6f, -1f, 1f) * 0.08f;
            c.rise += 0.62f * keep * (g != null && g.kind == Hold.Gold ? 1.8f : 1f);
            c.hand = 1 - c.hand;
            c.pulls++;
            if (g == null) return;
            c.reach = new Vector3(g.at.x, g.at.y - c.height, 0f);
            if (g.kind == Hold.Brown && Random.value > c.skill) Break(c, g);
            else if (g.kind == Hold.Gold) { g.gone = true; g.t.gameObject.SetActive(false); c.golds++; }
        }

        Climber Me(int p) => _climbers[p + 1];

        void Ring(Climber c)
        {
            c.height = Top;
            c.finished = _clock;
            Order();
            ArcadeSfx.Play(ArcadeSfx.Bell, c.Human ? 1f : 0.4f);
            Sparks.Burst(new Vector3(c.x, Top + 2.4f, -0.2f), Look.Yellow, 40, 4f, 0.08f);
            FileLog.Write($"[Climb] {c.name} rang the bell {c.place}. in {_clock:0.0} s: {c.pulls} pulls, gold {c.golds}, falls {c.falls}");
            if (!c.Human) return;
            AddPoints(c.player, new[] { 1000, 650, 400, 200 }[c.place - 1]);
            _split.Call(c.player, $"{c.place}. MJESTO!\n<size=44>{_clock:0.0} s</size>", c.place == 1 ? Look.Yellow : Color.white, 5f, 96);
            ArcadeSfx.Play(c.place == 1 ? ArcadeSfx.Fanfare : ArcadeSfx.Cheer, 0.8f);
        }

        void Stones(float dt)
        {
            _stoneClock -= dt;
            if (_stoneClock <= 0f)
            {
                // Over the climber in front, now and then over someone else.
                _stoneClock = Random.Range(4f, 7f);
                Climber target = null;
                foreach (var c in _climbers) if (c.finished < 0f && c.height > 3f && (target == null || c.height > target.height)) target = c;
                if (Random.value < 0.4f) target = _climbers[Random.Range(0, Climbers)];
                if (target != null && target.finished < 0f && target.height > 2f)
                    for (int i = 0; i < _stones.Count; i++)
                        if (!_stones[i].t.gameObject.activeSelf)
                        {
                            _stones[i] = (_stones[i].t, target.index, Top + 3f, 0f);
                            _stones[i].t.gameObject.SetActive(true);
                            if (target.Human) _split.Call(target.player, "KAMEN! Makni se u stranu", Look.Orange, 1.4f, 52);
                            break;
                        }
            }
            for (int i = 0; i < _stones.Count; i++)
            {
                var (t, lane, y, speed) = _stones[i];
                if (!t.gameObject.activeSelf) continue;
                speed += 9.81f * dt * 0.45f;
                y -= speed * dt;
                var c = _climbers[lane];
                // A step to the side gets out of the way: the climber hangs off one arm.
                float dodge = c.Human ? Mathf.Abs(c.body.Hips.x - c.home) : Random.value < c.skill * 0.04f ? 1f : 0f;
                if (y < c.height + 1.9f && y > c.height + 1.2f && dodge < 0.18f && _clock - c.stoneAt > 1f && c.finished < 0f)
                {
                    c.stoneAt = _clock;
                    c.slip += 1.2f;
                    c.falls++;
                    c.held[0] = c.held[1] = null;
                    Sparks.Burst(new Vector3(c.x, y, -0.1f), new Color(0.6f, 0.58f, 0.55f), 24, 3f, 0.08f);
                    if (c.Human) { _split.Call(c.player, "AU!", Look.Coral, 0.9f, 72); ArcadeSfx.Play(ArcadeSfx.BodyShot, 0.8f); Shake(0.12f); }
                    t.gameObject.SetActive(false);
                }
                else if (y < -1f) t.gameObject.SetActive(false);
                t.position = new Vector3(c.x, y, -0.05f);
                t.Rotate(200f * dt, 90f * dt, 0f);
                _stones[i] = (t, lane, y, speed);
            }
        }

        void Order()
        {
            foreach (var c in _climbers)
            {
                int place = 1;
                foreach (var o in _climbers)
                    if (o != c && (c.finished >= 0f ? o.finished >= 0f && o.finished < c.finished : o.finished >= 0f || o.height > c.height)) place++;
                c.place = place;
            }
        }

        void Finish()
        {
            _overAt = _clock + 3f;
            if (!Versus) _rivalNote = Rivals.Book("Penjanje", Me(0).place == 1, true);
        }

        protected override void OnRoundEnd()
        {
            Order();
            ArcadeSfx.Crowd(0.04f);
            _split.Quiet();
            foreach (var ring in _rings) ring.gameObject.SetActive(false);
        }

        protected override int Winner() => Me(0).place < Me(1).place ? 0 : 1;

        string Line(Climber c) => $"{c.place}. {c.name}{(c.finished >= 0f ? $" {c.finished:0.0} s" : $" {c.height:0.0} m")}";

        protected override string ResultText(bool record, int best)
        {
            var me = Me(0);
            var order = (Climber[])_climbers.Clone();
            System.Array.Sort(order, (a, b) => a.place.CompareTo(b.place));
            return $"{me.place}. MJESTO|{string.Join("  ·  ", System.Array.ConvertAll(order, Line))}\nPovlačenja {me.pulls}, zlatna {me.golds}, padovi {me.falls}{(_rivalNote != "" ? $"  ·  {_rivalNote}" : "")}";
        }

        protected override string TwoPlayerResult() =>
            $"{NameOf(Winner())} POBJEĐUJE|{Line(Me(0))}  ·  povlačenja {Me(0).pulls}\n{Line(Me(1))}  ·  povlačenja {Me(1).pulls}";

        // ---------- What is seen ----------

        protected override void OnAnyFrame(float dt)
        {
            if (Paused) return;
            int ring = 0;
            foreach (var c in _climbers)
            {
                c.shown = Mathf.Lerp(c.shown, c.height, 1f - Mathf.Exp(-dt / 0.06f));
                Show(c, dt);
                _bars[c.index].rectTransform.localScale = new Vector3(1f, Mathf.Clamp01(c.shown / Top), 1f);
                if (!c.Human || Current != Phase.Play || c.finished >= 0f || !c.body.Visible) continue;
                // A ring round the hold each free hand can take next.
                for (int side = 0; side < 2 && ring < _rings.Length; side++)
                {
                    if (c.held[side] != null) continue;
                    var g = Near(c, c.body.Hand(side), c.body.Shoulders, out _);
                    if (g == null) continue;
                    var t = _rings[ring++];
                    t.gameObject.SetActive(true);
                    t.position = new Vector3(c.x + g.at.x, g.at.y, 0.12f);
                    t.localScale = Vector3.one * (0.42f + Mathf.Sin(Time.time * 6f) * 0.03f);
                }
            }
            for (; ring < _rings.Length; ring++) _rings[ring].gameObject.SetActive(false);
            bool play = Current is Phase.Play or Phase.Countdown;
            _bars[0].transform.parent.parent.gameObject.SetActive(play);
            for (int p = 0; p < 2; p++)
            {
                var c = _climbers[p + 1];
                _place[p].transform.parent.gameObject.SetActive(play && c.Human);
                if (!c.Human) continue;
                _place[p].text = $"{c.place}.<size=36>/{Climbers}</size>";
                _place[p].color = c.place == 1 ? Look.Yellow : Color.white;
                _info[p].text = $"{c.shown:0.0} / {Top:0} m\n{_clock:0.0} s";
            }
            _split.Tick();
            Cameras(dt);
        }

        void Show(Climber c, float dt)
        {
            var person = c.person;
            if (person == null) return;
            // The climber hangs on the wall: hips half a metre out, the floor for the feet is where the climber stands now.
            Vector3 stand = new Vector3(c.x, c.shown, -0.35f);
            person.floor = stand.y;
            if (c.Human)
            {
                Vector3 hips = new Vector3(c.body.Visible ? c.body.Hips.x : c.home, 0f, 0f);
                person.source = c.body;
                person.pose = null;
                person.yaw = 360f;
                person.turnPivot = hips;
                person.offset = stand + new Vector3(Mathf.Clamp(hips.x - c.home, -0.4f, 0.4f), 0f, 0f) - hips;
                return;
            }
            var q = c.puppet;
            bool done = c.finished >= 0f;
            float cycle = Mathf.Repeat(c.next, 1f);
            Vector3 up = new Vector3(c.hand == 0 ? -0.3f : 0.3f, Mathf.Lerp(1.55f, 2.05f, Mathf.Clamp01(c.rise * 2f)), 0.18f);
            Vector3 low = new Vector3(c.hand == 0 ? 0.28f : -0.28f, 1.5f, 0.2f);
            if (done) { up = new Vector3(0.3f, 2f + Mathf.Sin(Time.time * 8f) * 0.06f, 0.05f); low = new Vector3(-0.3f, 2f, 0.1f); }
            float k = 1f - Mathf.Exp(-dt / 0.08f);
            q.right = Vector3.Lerp(q.right, c.hand == 1 ? up : low, k);
            q.left = Vector3.Lerp(q.left, c.hand == 0 ? up : low, k);
            q.dip = 0.12f + Mathf.Sin(cycle * Mathf.PI) * 0.06f;
            q.bend = -0.05f;
            q.lean = (c.hand == 0 ? -0.04f : 0.04f);
            q.stanceWidth = 0.24f;
            q.stanceDepth = 0f;
            q.position = stand;
            q.yaw = 0f;
            q.stride = Vector3.zero;
            q.Solve(dt);
            person.pose = q.joints;
            person.yaw = 0f;
        }

        void Cameras(float dt)
        {
            for (int p = 0; p < (Versus ? 2 : 1); p++)
            {
                var c = Me(p);
                float y = Mathf.Min(c.shown, Top);
                Vector3 eye = new Vector3(c.x + (Versus ? 0f : -0.9f), y + 0.55f, -6.4f), look = new Vector3(c.x + (Versus ? 0f : -0.6f), y + 2.3f, 0.4f);
                float soft = 0.18f;
                if (Current == Phase.Ready)
                {
                    eye = new Vector3(Mathf.Sin(Time.time * 0.2f) * 3f, 3.2f, -12f);
                    look = new Vector3(0f, 7f, 0.5f);
                    soft = 0.5f;
                }
                else if (c.finished >= 0f) { eye = new Vector3(c.x - 1.4f, Top + 2.2f, -4f); look = new Vector3(c.x, Top + 1.2f, 0f); soft = 0.4f; }
                var (e, l) = _split.Aim(p, eye, look, soft, dt);
                if (p == 0) PlaceCamera(e, l);
            }
        }

        // ---------- The simulated players ----------

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => 0f;
        public float BotLift() => 0f;

        readonly float[] _botAt = new float[2];
        readonly int[] _botHand = new int[2];

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length && p < 2; p++)
            {
                var c = Me(p);
                if (!c.Human || c.body == null) continue;
                var body = c.body;
                float middle = simulators.Length < 2 ? 0f : p == 0 ? -0.8f : 0.8f;
                Vector3 left = new Vector3(body.Hips.x - 0.3f, 1.4f, 0.2f), right = new Vector3(body.Hips.x + 0.3f, 1.4f, 0.2f);
                if (Current == Phase.Play && c.finished < 0f)
                {
                    // Reach for a hold with one hand, pull it down, then the other hand.
                    int side = _botHand[p];
                    _botAt[p] += Time.deltaTime;
                    Vector3 shoulders = body.Shoulders;
                    var g = c.held[side] ?? Near(c, body.Hand(side), shoulders, out _);
                    Vector3 hand;
                    if (c.held[side] == null)
                    {
                        hand = g != null ? new Vector3(shoulders.x - c.home + g.at.x, shoulders.y + (g.at.y - c.height - 1.35f), 0.25f) : new Vector3(shoulders.x + (side == 0 ? -0.25f : 0.25f), shoulders.y + 0.5f, 0.25f);
                        if (_botAt[p] > 1.6f) { _botHand[p] = 1 - side; _botAt[p] = 0f; }
                    }
                    else
                    {
                        hand = new Vector3(shoulders.x + (side == 0 ? -0.25f : 0.25f), body.Hips.y + 0.1f, 0.25f);
                        if (_botAt[p] > 0.5f) { _botHand[p] = 1 - side; _botAt[p] = 0f; }
                    }
                    if (side == 0) left = hand; else right = hand;
                }
                BotDriver.Exact(simulators[p], left, right, middle, 0f, 1.5f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = string.Join(" | ", System.Array.ConvertAll(_climbers, c => $"{(c.Human ? "P" + (c.player + 1) : $"rival {c.skill:0.00}")} {c.place}. {(c.finished >= 0f ? $"{c.finished:0.0} s" : $"{c.height:0.0} m")}, pulls {c.pulls}, gold {c.golds}, falls {c.falls}"));
            bool ok = Me(0).height >= Top * 0.6f;
            if (Versus) ok &= Me(1).height >= Top * 0.6f;
            return ok;
        }
    }
}
