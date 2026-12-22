using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Refleksi: round pads stand around the player on posts (high and low, left and right) and two lie on the floor.
    /// One lights up: touch it with a hand, or step on a floor pad with a foot, as fast as you can. The quicker, the
    /// more points, and the reaction time is shown. Later two light at once (one per hand), and a red pad must NOT
    /// be touched. The last part is a bubble round: bubbles float up around the player, pop them with the hands.
    /// For two, each player has their own pads; the same pad lights for both, so it is a straight race.
    /// </summary>
    public sealed class LightsGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float Touch = 0.26f, FootTouch = 0.3f, BubbleShare = 0.3f;

        sealed class Pad
        {
            public Transform t;
            public Material light;
            public Vector3 at;          // relative to the player's home spot
            public bool floor;
        }

        sealed class Bubble
        {
            public Transform t;
            public Vector3 at;          // relative to the player's home spot
            public float speed, phase;
        }

        sealed class Station
        {
            public readonly List<Pad> pads = new List<Pad>();
            public readonly List<Bubble> bubbles = new List<Bubble>();
            public float home, laneX;
            public int hits, wrong, popped, misses;
            public float reaction, best = 9f;
            public readonly bool[] done = new bool[2];
        }

        protected override bool ScoreRival => true;
        protected override string Title => "REFLEKSI";
        protected override bool TwoPlayers => true;
        protected override bool HandsUpIsAMove => true;
        protected override string HowTo =>
            "Kad se jastučić upali, dotakni ga rukom (ili stani na onaj na podu) što brže!\nCrveni NE diraj. Na kraju: mjehurići, pucaj ih rukama.\nŠto brža reakcija, to više bodova.";
        protected override Color Accent => Look.Violet;
        protected override float RoundSeconds => 60f;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Park);

        static readonly Vector3[] Spots =
        {
            new Vector3(-0.62f, 1.75f, 0.15f), new Vector3(0.62f, 1.75f, 0.15f),
            new Vector3(-0.72f, 1.2f, 0.15f), new Vector3(0.72f, 1.2f, 0.15f),
            new Vector3(-0.55f, 0.75f, 0.2f), new Vector3(0.55f, 0.75f, 0.2f),
            new Vector3(0f, 2.05f, 0.2f),
            new Vector3(-0.55f, 0.02f, 0.1f), new Vector3(0.55f, 0.02f, 0.1f),
        };

        readonly Station[] _stations = { new Station(), new Station() };
        readonly List<int> _lit = new List<int>();
        int _red = -1, _lights;
        float _litFor, _gap, _timeOut;
        bool _bubbles;
        Material _off, _postMaterial, _bubbleMaterial;
        Text _info;

        float LaneX(int p) => PlayerCount > 1 ? (p == 0 ? -1.3f : 1.3f) : 0f;

        protected override void Build()
        {
            _off = Outdoor.Paint(new Color(0.85f, 0.88f, 0.9f), 0.5f);
            _postMaterial = Outdoor.Paint(new Color(0.3f, 0.32f, 0.36f), 0.5f);
            _bubbleMaterial = Outdoor.Glass(new Color(0.75f, 0.9f, 1f), 0.35f, 0.9f);
            var pill = Look.HudPill(ScreenRoot, "Info", 26f);
            UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -232f), new Vector2(900f, 60f));
            _info = Look.Text(pill.transform, "", 28, Color.white);
            UiKit.Fill(_info.rectTransform);
        }

        protected override void OnPlayersChosen() => BuildStations();

        void BuildStations()
        {
            for (int p = 0; p < 2; p++)
            {
                var s = _stations[p];
                foreach (var pad in s.pads) Destroy(pad.t.gameObject);
                s.pads.Clear();
                if (p >= PlayerCount) continue;
                s.laneX = LaneX(p);
                foreach (var spot in Spots)
                {
                    var pad = new Pad { at = spot, floor = spot.y < 0.1f };
                    pad.t = new GameObject("Pad").transform;
                    pad.t.SetParent(transform, false);
                    pad.light = Outdoor.Paint(new Color(0.85f, 0.88f, 0.9f), 0.5f);
                    if (pad.floor)
                        Outdoor.Solid("Disc", Neon.Cylinder, pad.light, pad.t, Vector3.zero, new Vector3(0.42f, 0.02f, 0.42f));
                    else
                    {
                        // A round pad on a thin post, turned to face the player.
                        Outdoor.Solid("Disc", Neon.Cylinder, pad.light, pad.t, Vector3.zero, new Vector3(0.24f, 0.03f, 0.24f), Quaternion.Euler(90f, 0f, 0f));
                        Outdoor.Solid("Rim", Neon.Cylinder, _postMaterial, pad.t, new Vector3(0f, 0f, 0.025f), new Vector3(0.28f, 0.02f, 0.28f), Quaternion.Euler(90f, 0f, 0f));
                        Outdoor.Solid("Post", Neon.Cylinder, _postMaterial, pad.t, new Vector3(0f, -spot.y * 0.5f, 0.06f), new Vector3(0.035f, spot.y * 0.5f, 0.035f));
                    }
                    s.pads.Add(pad);
                }
            }
            if (PlayerCount > 1) PlaceCamera(new Vector3(0f, 2.1f, -4.4f), new Vector3(0f, 1.1f, 1.5f));
            else PlaceCamera(new Vector3(0f, 1.8f, -3.2f), new Vector3(0f, 1.1f, 1.5f));
        }

        protected override void OnRoundStart()
        {
            if (_stations[0].pads.Count == 0 || PlayerCount > 1 && _stations[1].pads.Count == 0) BuildStations();
            for (int p = 0; p < 2; p++)
            {
                var s = _stations[p];
                s.hits = s.wrong = s.popped = s.misses = 0;
                s.reaction = 0f;
                s.best = 9f;
                foreach (var b in s.bubbles) Destroy(b.t.gameObject);
                s.bubbles.Clear();
                var body = BodyOf(p);
                s.home = body != null && body.Visible ? body.Hips.x : 0f;
            }
            _lit.Clear();
            _red = -1;
            _lights = 0;
            _gap = 1f;
            _bubbles = false;
            Place();
            Info();
        }

        float Progress => Mathf.Clamp01(PlayTime / RoundLength);

        void Place()
        {
            for (int p = 0; p < PlayerCount; p++)
            {
                var s = _stations[p];
                foreach (var pad in s.pads) pad.t.position = new Vector3(s.laneX + pad.at.x, pad.at.y, pad.at.z);
                var avatar = AvatarOf(p);
                if (avatar != null) avatar.offset = new Vector3(s.laneX - s.home, 0f, 0f);
            }
        }

        protected override void OnPlay(float dt)
        {
            Place();
            if (!_bubbles && Progress > 1f - BubbleShare)
            {
                _bubbles = true;
                Clear();
                ShowBanner("MJEHURIĆI!", Look.Sky, 1.4f);
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.7f);
            }
            if (_bubbles) Bubbles(dt);
            else Lights(dt);
            Info();
        }

        // ---------- Lights ----------

        void Lights(float dt)
        {
            if (_lit.Count == 0 && _red < 0)
            {
                _gap -= dt;
                if (_gap <= 0f) Light();
                return;
            }
            _litFor += dt;
            for (int p = 0; p < PlayerCount; p++) Check(p);
            bool allDone = true;
            for (int p = 0; p < PlayerCount; p++) allDone &= _stations[p].done[0] && _stations[p].done[1];
            if (allDone || _litFor > _timeOut)
            {
                if (!allDone)
                    for (int p = 0; p < PlayerCount; p++)
                        if (!(_stations[p].done[0] && _stations[p].done[1]))
                        {
                            _stations[p].misses++;
                            BreakCombo(p);
                        }
                if (_litFor > _timeOut && _red >= 0 && _lit.Count == 0)
                    for (int p = 0; p < PlayerCount; p++) AddScore(p, 20, PadWorld(p, _red) + Vector3.up * 0.4f, Look.Green, "MIRNO! +20");
                Clear();
            }
        }

        void Light()
        {
            _lights++;
            _litFor = 0f;
            _lit.Clear();
            _red = -1;
            // Later: sometimes two pads (one each side), sometimes a red one that must be left alone.
            float r = Random.value;
            if (Progress > 0.3f && r < 0.18f) _red = Random.Range(0, Spots.Length - 2);
            else
            {
                int first = Random.Range(0, Spots.Length);
                _lit.Add(first);
                if (Progress > 0.2f && r < 0.5f && !(Spots[first].y < 0.1f))
                {
                    int second;
                    do second = Random.Range(0, Spots.Length - 2);
                    while (second == first || Mathf.Sign(Spots[second].x) == Mathf.Sign(Spots[first].x) && Spots[first].x != 0f || Spots[second].x == 0f);
                    _lit.Add(second);
                }
            }
            _timeOut = _red >= 0 ? 1.4f : Mathf.Lerp(2.4f, 1.3f, Progress) / Mathf.Sqrt(Prefs.Pace) + (_lit.Count > 1 ? 0.4f : 0f);
            for (int p = 0; p < PlayerCount; p++)
            {
                var s = _stations[p];
                s.done[0] = _lit.Count < 1;
                s.done[1] = _lit.Count < 2;
                if (_red >= 0) s.done[0] = s.done[1] = true;
                for (int i = 0; i < s.pads.Count; i++)
                    Tint(s.pads[i], i == _red ? new Color(0.95f, 0.2f, 0.18f) : _lit.Contains(i) ? Look.Green : new Color(0.85f, 0.88f, 0.9f), _lit.Contains(i) || i == _red);
            }
            ArcadeSfx.Play(_red >= 0 ? ArcadeSfx.Tick : ArcadeSfx.Chime, 0.6f, _red >= 0 ? 0.6f : 1f);
        }

        void Clear()
        {
            _lit.Clear();
            _red = -1;
            _gap = Random.Range(0.4f, 1.1f) / Mathf.Sqrt(Prefs.Pace);
            for (int p = 0; p < PlayerCount; p++)
                foreach (var pad in _stations[p].pads) Tint(pad, new Color(0.85f, 0.88f, 0.9f), false);
        }

        static void Tint(Pad pad, Color color, bool on)
        {
            pad.light.color = color;
            if (pad.light.HasProperty("_BaseColor")) pad.light.SetColor("_BaseColor", color);
            if (pad.light.HasProperty("_EmissionColor"))
            {
                pad.light.EnableKeyword("_EMISSION");
                pad.light.SetColor("_EmissionColor", on ? color * 0.9f : Color.black);
            }
        }

        Vector3 PadWorld(int p, int i) => _stations[p].pads[i].t.position;

        /// <summary>A joint in the world, where the avatar shows it.</summary>
        Vector3 World(int p, Vector3 joint) => joint + new Vector3(_stations[p].laneX - _stations[p].home, 0f, 0f);

        void Check(int p)
        {
            var s = _stations[p];
            var body = BodyOf(p);
            if (!body.Visible) return;
            for (int i = 0; i < s.pads.Count; i++)
            {
                bool lit = _lit.Contains(i), red = i == _red;
                if (!lit && !red) continue;
                int slot = lit ? _lit.IndexOf(i) : -1;
                if (lit && s.done[slot]) continue;
                if (!Touching(p, body, s.pads[i])) continue;
                Vector3 at = PadWorld(p, i);
                if (red)
                {
                    s.wrong++;
                    BreakCombo(p);
                    AddScore(p, -30, at + Vector3.up * 0.4f, Look.Coral, "NE CRVENI! -30");
                    ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
                    _red = -1;
                    Tint(s.pads[i], new Color(0.85f, 0.88f, 0.9f), false);
                    continue;
                }
                s.done[slot] = true;
                s.hits++;
                s.reaction += _litFor;
                s.best = Mathf.Min(s.best, _litFor);
                AddCombo(p);
                int points = Mathf.RoundToInt(Mathf.Lerp(100f, 30f, Mathf.Clamp01((_litFor - 0.35f) / 1.4f))) + 5 * Mathf.Min(ComboOf(p), 10);
                // The first of two players to touch it gets a little more.
                bool first = PlayerCount > 1 && !_stations[1 - p].done[slot];
                if (first) points += 15;
                var color = PlayerCount > 1 ? PlayersView.Colors[p] : Look.Green;
                AddScore(p, points, at + new Vector3((at.x >= 0f ? 1f : -1f) * 0.5f, -0.2f, 0f), color, $"{_litFor:0.00} s  +{points}");
                Sparks.Burst(at, color, 18, 2f, 0.05f);
                ArcadeSfx.Play(ArcadeSfx.Pop, 0.8f, 1.2f + 0.05f * Mathf.Min(ComboOf(p), 8));
                Tint(s.pads[i], new Color(0.85f, 0.88f, 0.9f), false);
                PoseRecorder.Action("pad");
            }
        }

        bool Touching(int p, BodySpace body, Pad pad)
        {
            if (pad.floor)
            {
                foreach (int foot in new[] { BodySpace.LeftAnkle, BodySpace.RightAnkle })
                {
                    Vector3 f = World(p, body.Joint(foot));
                    if (Mathf.Abs(f.x - pad.t.position.x) < FootTouch && f.y < 0.35f) return true;
                }
                return false;
            }
            for (int side = 0; side < 2; side++)
            {
                Vector3 h = World(p, body.Hand(side));
                if (Vector2.Distance(new Vector2(h.x, h.y), new Vector2(pad.t.position.x, pad.t.position.y)) < Touch) return true;
            }
            return false;
        }

        // ---------- Bubbles ----------

        void Bubbles(float dt)
        {
            for (int p = 0; p < PlayerCount; p++)
            {
                var s = _stations[p];
                if (s.bubbles.Count < 4 && Random.value < dt * 2.4f * Mathf.Sqrt(Prefs.Pace))
                {
                    var b = new Bubble { at = new Vector3(Random.Range(-0.75f, 0.75f), 0.5f, 0.2f), speed = Random.Range(0.35f, 0.6f), phase = Random.value * 6f };
                    b.t = Outdoor.Solid("Bubble", Neon.Sphere, _bubbleMaterial, transform, Vector3.zero, Vector3.one * 0.26f, null, false).transform;
                    s.bubbles.Add(b);
                }
                var body = BodyOf(p);
                for (int i = s.bubbles.Count - 1; i >= 0; i--)
                {
                    var b = s.bubbles[i];
                    b.at.y += b.speed * dt;
                    b.at.x += Mathf.Sin(Time.time * 2f + b.phase) * 0.15f * dt;
                    b.t.position = new Vector3(s.laneX + b.at.x, b.at.y, b.at.z);
                    bool popped = false;
                    if (body.Visible)
                        for (int side = 0; side < 2 && !popped; side++)
                        {
                            Vector3 h = World(p, body.Hand(side));
                            popped = Vector2.Distance(new Vector2(h.x, h.y), new Vector2(b.t.position.x, b.t.position.y)) < 0.24f;
                        }
                    if (popped)
                    {
                        s.popped++;
                        AddCombo(p);
                        int points = 25 + 5 * Mathf.Min(ComboOf(p), 8);
                        AddScore(p, points, b.t.position + Vector3.up * 0.3f, PlayerCount > 1 ? PlayersView.Colors[p] : Look.Sky, $"+{points}");
                        Sparks.Burst(b.t.position, new Color(0.8f, 0.95f, 1f), 16, 2f, 0.04f);
                        ArcadeSfx.Play(ArcadeSfx.Pop, 0.8f, 1.6f);
                    }
                    if (popped || b.at.y > 2.4f)
                    {
                        Destroy(b.t.gameObject);
                        s.bubbles.RemoveAt(i);
                    }
                }
            }
        }

        protected override void OnRoundEnd()
        {
            Clear();
            for (int p = 0; p < 2; p++)
            {
                foreach (var b in _stations[p].bubbles) Destroy(b.t.gameObject);
                _stations[p].bubbles.Clear();
            }
        }

        string Average(int p) => _stations[p].hits > 0 ? $"{_stations[p].reaction / _stations[p].hits:0.00} s" : "–";

        void Info()
        {
            string Line(int p) => $"{(PlayerCount > 1 ? NameOf(p) + ": " : "")}{_stations[p].hits} pogodaka, prosjek {Average(p)}" + (_bubbles ? $", mjehurića {_stations[p].popped}" : "");
            _info.text = PlayerCount > 1 ? $"{Line(0)}   ·   {Line(1)}" : Line(0);
        }

        protected override string ResultText(bool record, int best)
        {
            var s = _stations[0];
            string fastest = s.best < 9f ? $" · najbrža {s.best:0.00} s" : "";
            return $"{FinalScore}|prosječna reakcija {Average(0)}{fastest} · mjehurića {s.popped}" + (record ? "  ·  NOVI REKORD!" : $"  ·  Rekord: {best}");
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            string Line(int p) => $"{NameOf(p)}: {PlayerScores[p]} (prosjek {Average(p)})";
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{Line(0)}   ·   {Line(1)}";
        }

        // ---------- The simulated players: reach for the lit pads after a human-like delay, step on floor pads ----------

        readonly float[] _delay = { 0.35f, 0.5f };

        Vector3? Hand(int p, BodySpace body, int side)
        {
            if (Current != Phase.Play || p >= PlayerCount) return null;
            var s = _stations[p];
            if (_bubbles)
            {
                Bubble near = null;
                float best = float.MaxValue;
                foreach (var b in s.bubbles)
                {
                    if ((b.at.x > 0f) != (side == 1)) continue;
                    if (b.at.y < 0.9f) continue;
                    float d = b.at.y;
                    if (d < best) { best = d; near = b; }
                }
                return near != null ? new Vector3(near.at.x + s.home, near.at.y + near.speed * 0.25f, 0.2f) : (Vector3?)null;
            }
            if (_litFor < _delay[p]) return null;
            foreach (int i in _lit)
            {
                var spot = Spots[i];
                if (spot.y < 0.1f || s.done[_lit.IndexOf(i)]) continue;
                bool right = spot.x > 0f || spot.x == 0f && side == 1;
                if (right != (side == 1)) continue;
                return new Vector3(spot.x + s.home, spot.y, 0.2f);
            }
            return null;
        }

        float? Step(int p)
        {
            if (Current != Phase.Play || _bubbles || p >= PlayerCount || _litFor < _delay[p]) return null;
            var s = _stations[p];
            foreach (int i in _lit)
                if (Spots[i].y < 0.1f && !s.done[_lit.IndexOf(i)]) return s.home + Spots[i].x;
            return s.home;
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
                BotDriver.Drive(simulators[p], side => Hand(player, body, side), Step(player), 0f, null, _stations[p].home);
            }
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}, lights {_lights}: " + string.Join("; ", System.Array.ConvertAll(new[] { 0, 1 }, p =>
                p < PlayerCount ? $"P{p + 1} hits {_stations[p].hits}, misses {_stations[p].misses}, red touched {_stations[p].wrong}, average {Average(p)}, bubbles {_stations[p].popped}" : "")).TrimEnd(' ', ';');
            bool ok = _lights >= 8;
            for (int p = 0; p < PlayerCount; p++) ok &= _stations[p].hits >= 6 && _stations[p].hits > _stations[p].misses && _stations[p].popped >= 2;
            return ok;
        }
    }
}
