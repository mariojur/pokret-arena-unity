using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Penjanje: a speed-climbing race up four walls beside each other to the bell at the top, as in the real sport.
    /// Reach a hand up to a hold over you and pull it down: the arms lift the climber. Then push with the legs: a
    /// squat and standing up again while holding on lifts the climber too. Holds lie to the left and right, so the
    /// player reaches across. The forearms tire: hanging on one arm and pulling cost strength, two hands on the wall
    /// rest them; with no strength left the climber slips down a little and must shake the arms out. Alone against
    /// three rivals; two players each on their half.
    /// </summary>
    public sealed class ClimbGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float Top = 16f, Apart = 3.2f, Gain = 1.2f, Reach = 0.26f, MostPull = 0.45f, Fastest = 1.25f, Legs = 0.65f;
        // The legs lift more than the arms (research 23.12.: in real climbing the legs do the main work).
        const float LegGain = 2f;
        const int Climbers = 4;

        protected override string Title => "PENJANJE";
        protected override bool TwoPlayers => true;
        protected override bool Timed => false;
        protected override float RoundSeconds => 600f;
        protected override string HowTo =>
            "Utrka do zvona na vrhu!\nDigni ruku do hvatišta iznad sebe i povuci je dolje. Onda čučni i ustani: noge te guraju gore.\nRuke se umaraju: drži se objema rukama da se odmoriš.";
        protected override string RivalLine => $"{Rivals.Name("Penjanje", true)} i društvo  ·  {Rivals.Line("Penjanje")}";
        protected override Color Accent => Look.Coral;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Cliff);

        sealed class Grip
        {
            public Vector2 at; // x from the wall's middle, height
            public Transform t;
            public Vector3 size;
            public float grabbed = -9f;
            public bool gone;
        }

        sealed class Climber
        {
            public int player = -1, index;
            public string name;
            public float x, height, shown, rise, slip, finished = -1f, wait;
            // Strength in the forearms, 0..1; the legs' push since the last hold; until when the arms must be shaken out.
            public float strength = 1f, legLow, legGot, shakeUntil = -1f;
            public PoseCharacter person;
            public BodySpace body;
            public readonly List<Grip> grips = new List<Grip>();
            // A hand on a hold: where it took it, and since when.
            public readonly Grip[] held = new Grip[2];
            public readonly float[] from = new float[2], since = new float[2], got = new float[2];
            public int pulls, steps, falls, place;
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
        Material _plain, _bell, _ring;
        readonly Transform[] _rings = new Transform[4];
        readonly Text[] _place = new Text[2], _info = new Text[2];
        Image[] _bars;
        float _clock, _overAt = -1f;
        string _rivalNote = "";

        public bool Versus { get; private set; }
        static float LaneX(int i) => (i - (Climbers - 1) * 0.5f) * Apart;

        RockFace _face;
        // Place badges that ride over the climbers' heads (gold, silver, bronze, grey) and the big race clock.
        readonly Transform[] _badges = new Transform[Climbers];
        Text _bigClock;
        readonly Transform[] _ropes = new Transform[Climbers];
        static readonly Color[] RouteColors = { new Color(0.62f, 0.35f, 0.9f), new Color(0.15f, 0.55f, 1f), new Color(1f, 0.4f, 0.3f), new Color(0.2f, 0.78f, 0.35f) };

        protected override void Build()
        {
            _people = new[] { Avatar.character, Avatar2 != null ? Avatar2.character : null };
            Avatar.enabled = false;
            if (Avatar2 != null) Avatar2.enabled = false;
            for (int i = 0; i < 3; i++) _rivals[i] = TakeCharacter("Opponent " + (i + 1));
            _plain = Outdoor.Paint(new Color(0.2f, 0.55f, 0.85f), 0.4f);
            _bell = Outdoor.Paint(new Color(1f, 0.78f, 0.18f), 0.85f);
            _ring = Neon.Fade(new Color(1f, 1f, 1f, 0.85f), Texture2D.whiteTexture);
            Wall();
            for (int i = 0; i < Climbers; i++) _climbers[i] = new Climber { index = i, x = LaneX(i), puppet = new Puppet() };
            for (int i = 0; i < 4; i++)
            {
                _rings[i] = Neon.Shape("Reach", Neon.ThinRing, _ring, transform).transform;
                _rings[i].gameObject.SetActive(false);
            }
            _split = new SplitScreen(ScreenRoot, Stage.View, true);
            // The sun from the side and a little low, so it grazes the rock and every bump and ledge throws a shadow.
            if (RenderSettings.sun != null) RenderSettings.sun.transform.rotation = Quaternion.Euler(28f, -62f, 0f);
            Color[] medal = { new Color(1f, 0.78f, 0.2f), new Color(0.8f, 0.82f, 0.86f), new Color(0.8f, 0.5f, 0.28f), new Color(0.35f, 0.4f, 0.48f) };
            for (int k = 0; k < Climbers; k++)
            {
                var badge = new GameObject("Badge " + (k + 1)).transform;
                badge.SetParent(transform, false);
                Outdoor.Solid("Disc", Neon.Cylinder, Outdoor.Paint(medal[k], 0.6f), badge, Vector3.zero, new Vector3(0.42f, 0.03f, 0.42f), Quaternion.Euler(90f, 0f, 0f), false);
                var face = new GameObject("Number").transform;
                face.SetParent(badge, false);
                face.localPosition = new Vector3(0f, 0f, -0.03f);
                Arena.Label(face, (k + 1) + ".", Look.Heavy, 0.022f, k == 3 ? Color.white : new Color(0.08f, 0.1f, 0.16f));
                _badges[k] = badge;
                badge.gameObject.SetActive(false);
            }
            Screen_();
            Seat(false);
        }

        /// <summary>The climbing wall: grey panels with a coloured frame, the bell at the top, mats below.</summary>
        void Wall()
        {
            var frame = Outdoor.Paint(new Color(0.96f, 0.45f, 0.2f), 0.4f);
            var dark = Outdoor.Paint(new Color(0.15f, 0.2f, 0.25f), 0.3f);
            var mat = Outdoor.Paint(new Color(0.14f, 0.45f, 0.5f), 0.2f);
            float width = Climbers * Apart;
            var wall = new GameObject("Walls").transform;
            wall.SetParent(transform, false);
            // One natural rock face for all four routes, wider than the routes so its ends are out of sight.
            _face = new RockFace(-width * 0.5f - 9f, -0.5f, width + 18f, Top + 6f, 0.3f)
            {
                // Bulges and ledges between and beside the routes; on a route the rock is calmer.
                Calm = x =>
                {
                    if (Mathf.Abs(x) > width * 0.5f + 0.4f) return 1f;
                    float r = Mathf.Repeat(x - LaneX(0), Apart), d = Mathf.Min(r, Apart - r);
                    return Mathf.Lerp(0.3f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1.5f, d)));
                },
            };
            _face.Build(transform);
            var rope = Outdoor.Paint(new Color(0.95f, 0.85f, 0.3f), 0.3f);
            for (int i = 0; i < Climbers; i++)
            {
                float x = LaneX(i), top = _face.Depth(x, Top + 2.6f);
                // The anchor with the bell at the top of each route, bolted into the rock.
                Outdoor.Solid("Bell Post", Neon.Cube, dark, wall, new Vector3(x, Top + 3.05f, top - 0.25f), new Vector3(0.12f, 0.12f, 0.6f), null, false);
                Outdoor.Solid("Bell", Outdoor.Cone, _bell, wall, new Vector3(x, Top + 2.55f, top - 0.5f), new Vector3(0.45f, 0.42f, 0.45f));
                Outdoor.Solid("Crash Pad", Neon.Cube, mat, wall, new Vector3(x, 0.18f, -1f), new Vector3(Apart - 0.3f, 0.36f, 2.2f));
                // A small sign with the metres every four metres, on the side of the route.
                for (int m = 4; m < Top; m += 4)
                {
                    float sx = x - Apart * 0.5f + 0.3f;
                    var sign = Outdoor.Solid("Metre", Neon.Quad, dark, wall, new Vector3(sx, m, _face.Depth(sx, m) - 0.08f), new Vector3(0.34f, 0.22f, 1f), null, false);
                    Arena.Label(sign.transform, m + " m", Look.Heavy, 0.02f, Color.white);
                }
                // The top rope from the anchor; its lower end follows the climber.
                _ropes[i] = Outdoor.Solid("Rope", Neon.Cylinder, rope, transform, new Vector3(x, Top, 0f), new Vector3(0.025f, 1f, 0.025f), null, false).transform;
            }
            CrowdMotion.Batch(wall.gameObject);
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
            // The race clock, big at the top, as on television.
            var clock = Look.HudPill(ScreenRoot, "Clock", 24f);
            UiKit.Place(clock.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(300f, 100f));
            _bigClock = Look.Text(clock.transform, "", 64, Color.white);
            UiKit.Fill(_bigClock.rectTransform);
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
            var colours = RouteColors;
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
                var g = new Grip { at = new Vector2(x, y) };
                // Holds in the route's own bright colour, some big jugs, some small crimps, on the rock's surface.
                float big = (float)random.NextDouble();
                g.size = new Vector3(0.17f + big * 0.1f, 0.13f + big * 0.07f, 0.16f);
                g.t = Outdoor.Solid("Hold", Scenery.Stone(k + c.index), Hold(c.index, k), transform,
                    new Vector3(c.x + x, y, _face.Depth(c.x + x, y) - 0.05f), g.size, Quaternion.Euler(0f, k * 47f, k * 31f)).transform;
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
            foreach (var c in _climbers)
            {
                Route(c);
                c.height = c.shown = c.rise = c.slip = 0f;
                c.finished = -1f;
                c.pulls = c.steps = c.falls = 0;
                c.strength = 1f;
                c.legGot = 0f;
                c.shakeUntil = -1f;
                c.held[0] = c.held[1] = null;
                c.next = Random.Range(0.4f, 0.9f);
                if (c.Human && c.body.Visible) { c.home = c.body.Hips.x; c.legLow = c.body.Rise; }
            }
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
                // The climber hangs at home on the wall (moving up to 0.4 m aside), so a hold is that far from home.
                Vector2 want = new Vector2(c.home + g.at.x, shoulders.y + up);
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
            bool shaking = _clock < c.shakeUntil;
            int holding = (c.held[0] != null ? 1 : 0) + (c.held[1] != null ? 1 : 0);
            // The forearms: one arm tires fast, two rest them.
            c.strength = Mathf.Clamp01(c.strength + dt * (holding == 2 ? 0.1f : holding == 1 ? -0.07f : 0.03f));
            // The legs: a squat, then standing up again while holding on, pushes the climber up.
            float rise = body.Rise;
            if (holding > 0 && !shaking)
            {
                if (rise < c.legLow) c.legLow = rise;
                float push = rise - c.legLow;
                if (push > 0.05f && c.legGot < Legs)
                {
                    float up = Mathf.Min(push * LegGain, Legs - c.legGot);
                    if (c.legGot < 0.15f && c.legGot + up >= 0.15f) c.steps++;
                    c.legGot += up;
                    c.rise += up;
                    c.legLow = rise;
                }
            }
            else c.legLow = rise;
            if (c.strength <= 0f && !shaking) Pumped(c);
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = body.Hand(side);
                var held = c.held[side];
                if (held == null)
                {
                    // Up and still near a hold: taken.
                    var g = Near(c, hand, body.Shoulders, out float d);
                    if (!shaking && g != null && d < Reach && hand.y > body.Head.y - 0.05f && body.HandSpeed(side).magnitude < 1.6f)
                    {
                        c.held[side] = g;
                        c.from[side] = hand.y;
                        c.since[side] = 0f;
                        c.got[side] = 0f;
                        c.legGot = 0f;
                        ArcadeSfx.Play(ArcadeSfx.Click, 0.6f, 1.3f);
                        // The hold answers: a short squeeze and a puff of chalk.
                        g.grabbed = Time.time;
                        if (g.t != null) Sparks.Dust(g.t.position + new Vector3(0f, 0.05f, -0.08f), new Color(0.95f, 0.95f, 0.92f), 0.35f);
                    }
                    continue;
                }
                c.since[side] += dt;
                // Pulling down: the climber goes up by as much, gold twice; let go at the hips or when the hand comes up again.
                float pulled = c.from[side] - hand.y;
                if (pulled > 0.04f)
                {
                    // One hold lifts the climber at most so far: then the other hand must find the next one.
                    float up = Mathf.Min(pulled * Gain, MostPull - c.got[side]);
                    c.strength -= up * 0.06f;
                    c.got[side] += up;
                    c.rise += up;
                    c.from[side] = hand.y;
                }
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
        }

        /// <summary>No strength left in the forearms: the climber slides down a little and shakes the arms out.</summary>
        void Pumped(Climber c)
        {
            c.slip += 0.7f;
            c.falls++;
            c.held[0] = c.held[1] = null;
            c.shakeUntil = _clock + 1.6f;
            c.strength = 0.35f;
            if (!c.Human) return;
            _split.Call(c.player, "RUKE SU UMORNE!\n<size=40>protresi ih, pa dalje</size>", Look.Coral, 1.4f, 60);
            ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
            Shake(0.06f);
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
            c.rise += 0.62f * keep;
            // Tired arms: a weaker climber must rest more often.
            c.strength -= Mathf.Lerp(0.09f, 0.04f, c.skill);
            if (c.strength <= 0f) { c.strength = 1f; c.next += 2f; c.falls++; }
            c.hand = 1 - c.hand;
            c.pulls++;
            if (g == null) return;
            c.reach = new Vector3(g.at.x, g.at.y - c.height, 0f);
        }

        Climber Me(int p) => _climbers[p + 1];

        void Ring(Climber c)
        {
            c.height = Top;
            c.finished = _clock;
            Order();
            ArcadeSfx.Play(ArcadeSfx.Bell, c.Human ? 1f : 0.4f);
            Sparks.Burst(new Vector3(c.x, Top + 2.4f, -0.2f), Look.Yellow, 40, 4f, 0.08f);
            FileLog.Write($"[Climb] {c.name} rang the bell {c.place}. in {_clock:0.0} s: {c.pulls} pulls, leg pushes {c.steps}, tired {c.falls}");
            if (!c.Human) return;
            Replay.Mark(new Vector3(c.x, Top - 1.2f, -0.4f), c.place == 1 ? "PRVI NA VRHU" : $"ZVONO · {c.place}. MJESTO", c.place == 1 ? 3f : 1f);
            AddPoints(c.player, new[] { 1000, 650, 400, 200 }[c.place - 1]);
            _split.Call(c.player, $"{c.place}. MJESTO!\n<size=44>{_clock:0.0} s</size>", c.place == 1 ? Look.Yellow : Color.white, 5f, 96);
            ArcadeSfx.Play(c.place == 1 ? ArcadeSfx.Fanfare : ArcadeSfx.Cheer, 0.8f);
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
            return $"{me.place}. MJESTO|{string.Join("  ·  ", System.Array.ConvertAll(order, Line))}\nPovlačenja {me.pulls}, guranja nogama {me.steps}, umaranja {me.falls}{(_rivalNote != "" ? $"  ·  {_rivalNote}" : "")}";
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
                    t.position = new Vector3(c.x + g.at.x, g.at.y, _face.Depth(c.x + g.at.x, g.at.y) - 0.16f);
                    t.localScale = Vector3.one * (0.42f + Mathf.Sin(Time.time * 6f) * 0.03f);
                }
            }
            for (; ring < _rings.Length; ring++) _rings[ring].gameObject.SetActive(false);
            bool play = Current is Phase.Play or Phase.Countdown;
            _bars[0].transform.parent.parent.gameObject.SetActive(play);
            _bigClock.transform.parent.gameObject.SetActive(play);
            _bigClock.text = $"{(int)(_clock / 60f)}:{_clock % 60f:00.0}";
            // Each place badge over the head of the climber in that place.
            for (int k = 0; k < Climbers; k++) _badges[k].gameObject.SetActive(false);
            if (play)
                foreach (var c in _climbers)
                {
                    if (c.place < 1 || c.place > Climbers) continue;
                    var badge = _badges[c.place - 1];
                    badge.gameObject.SetActive(true);
                    badge.position = new Vector3(c.x, c.shown + 2.55f + Mathf.Sin(Time.time * 3f + c.index) * 0.03f, -0.6f);
                }
            for (int p = 0; p < 2; p++)
            {
                var c = _climbers[p + 1];
                _place[p].transform.parent.gameObject.SetActive(play && c.Human);
                if (!c.Human) continue;
                _place[p].text = $"{c.place}.<size=36>/{Climbers}</size>";
                _place[p].color = c.place == 1 ? Look.Yellow : Color.white;
                int bars = Mathf.RoundToInt(c.strength * 8f);
                _info[p].supportRichText = true;
                _info[p].text = $"{c.shown:0.0} / {Top:0} m  ·  {_clock:0.0} s\n<color=#{(c.strength < 0.3f ? "FF8A70" : "7EE0A0")}>{new string('|', bars)}</color><color=#FFFFFF44>{new string('|', 8 - bars)}</color> snaga";
            }
            _split.Tick();
            Cameras(dt);
        }

        readonly System.Collections.Generic.Dictionary<int, Material> _holds = new System.Collections.Generic.Dictionary<int, Material>();

        Material Hold(int route, int k)
        {
            int shade = k % 3, key = route * 3 + shade;
            if (_holds.TryGetValue(key, out var m)) return m;
            var color = RouteColors[route] * (shade == 0 ? 1f : shade == 1 ? 0.85f : 1.12f);
            color.a = 1f;
            return _holds[key] = Outdoor.Paint(color, 0.35f);
        }

        void Show(Climber c, float dt)
        {
            // The holds squeeze for a moment when taken.
            foreach (var g in c.grips)
            {
                if (g.t == null || Time.time - g.grabbed > 0.5f) continue;
                float s = Time.time - g.grabbed;
                g.t.localScale = g.size * (1f + 0.3f * Mathf.Exp(-s * 9f) * Mathf.Cos(s * 20f));
            }
            // The top rope from the anchor to the harness at the hips.
            var line = _ropes[c.index];
            if (line != null)
            {
                Vector3 top = new Vector3(c.x, Top + 2.9f, _face.Depth(c.x, Top + 2.9f) - 0.25f);
                Vector3 harness = new Vector3(c.x, c.shown + 1.0f, -0.25f);
                if (c.person != null)
                {
                    var hips = c.person.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);
                    if (hips != null) harness = hips.position + new Vector3(0f, 0f, 0.05f);
                }
                line.position = (top + harness) * 0.5f;
                line.up = (top - harness).normalized;
                line.localScale = new Vector3(0.025f, (top - harness).magnitude * 0.5f, 0.025f);
            }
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
                        hand = g != null ? new Vector3(c.home + g.at.x, shoulders.y + (g.at.y - c.height - 1.35f), 0.25f) : new Vector3(shoulders.x + (side == 0 ? -0.25f : 0.25f), shoulders.y + 0.5f, 0.25f);
                        if (_botAt[p] > 1.6f) { _botHand[p] = 1 - side; _botAt[p] = 0f; }
                    }
                    else
                    {
                        hand = new Vector3(shoulders.x + (side == 0 ? -0.25f : 0.25f), body.Hips.y + 0.1f, 0.25f);
                        if (_botAt[p] > 0.5f) { _botHand[p] = 1 - side; _botAt[p] = 0f; }
                    }
                    if (side == 0) left = hand; else right = hand;
                }
                // After pulling, a squat and standing up for the legs' push.
                float lift = Current == Phase.Play && c.held[_botHand[p]] != null && _botAt[p] > 0.15f && _botAt[p] < 0.35f ? -0.25f : 0f;
                BotDriver.Exact(simulators[p], left, right, middle, lift, 1.5f);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = string.Join(" | ", System.Array.ConvertAll(_climbers, c => $"{(c.Human ? "P" + (c.player + 1) : $"rival {c.skill:0.00}")} {c.place}. {(c.finished >= 0f ? $"{c.finished:0.0} s" : $"{c.height:0.0} m")}, pulls {c.pulls}, legs {c.steps}, tired {c.falls}"));
            bool ok = Me(0).height >= Top * 0.6f;
            if (Versus) ok &= Me(1).height >= Top * 0.6f;
            return ok;
        }
    }
}
