using System.Collections.Generic;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Boks meč: in a boxing ring on the beach, a see-through sparring partner throws pads on the beat of the
    /// music, and the player punches them when they arrive. Padded bars at head height must be ducked under,
    /// and padded walls on one side dodged by stepping away. Every hit takes energy from the partner;
    /// when it runs out, the next round starts. Seen through the player's eyes, with red gloves.
    ///
    /// Two players box each other (<see cref="Versus"/>): two real 3D boxers face each other in the ring, each copying
    /// their player. A straight punch towards the TV (or a fast hook) lands unless the other guards the face with both
    /// hands up, or slips aside or ducks. Hits score and take energy; at zero it is a knock-out, otherwise the most
    /// points after the time wins. Partly in BoxVersus.cs.
    /// </summary>
    public sealed partial class BoxGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float SpawnZ = 4.2f, HitZ = 0.35f, Travel = 1.6f, PartnerZ = 4.6f;
        const float PadRadius = 0.2f, ReachRadius = 0.42f;

        enum Kind { Pad, Beam, LeftWall, RightWall }

        sealed class Thing
        {
            public Kind kind;
            public Transform transform, marker;
            public Material markerMaterial;
            public Vector3 target;
            public float arrive, spawn;
            public bool alive, resolved;
            public int colour;
            // What the game saw while the pad was in reach, for the log: nearest hand and fastest moves.
            public float nearest = 9f, fastForward, fastAcross;
        }

        protected override string Title => "BOKS MEČ";
        protected override string HowTo =>
            "Sam: udaraj mete kad dolete, sagni se ispod palice,\nzid izbjegni korakom u stranu.\nDvoje: meč! Udarac prema TV-u ili kroše.\nBlok: obje ruke ispred lica. Izmak: nagni se ili čučni.";
        protected override bool TwoPlayers => true;
        // Three rounds of about 29 s and a moment for the winner.
        protected override float RoundSeconds => 90f;
        // A high guard is part of boxing: pausing needs both hands up for longer.
        protected override bool HandsUpIsAMove => true;
        protected override Color Accent => UI.Look.Orange;
        // Indoors: a boxing arena with a crowd, lights over the ring and our own banners.
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Arena);
        protected override PlayerAvatar.Gear HandGear => PlayerAvatar.Gear.Gloves;
        protected override Color[] HandColors => new[] { new Color(0.85f, 0.12f, 0.15f), new Color(0.85f, 0.12f, 0.15f) };
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;

        static readonly Color[] PadColors = { new Color(0.2f, 0.55f, 0.95f), new Color(0.92f, 0.2f, 0.22f), new Color(1f, 0.78f, 0.15f) };
        Transform _partner, _partnerBody;
        readonly Transform[] _partnerArms = new Transform[2], _partnerFists = new Transform[2];
        readonly float[] _throwAt = { -9f, -9f };
        float _partnerEnergy = 1f, _playerEnergy = 1f, _partnerX;
        Image _partnerBar, _playerBar;
        Text[] _barLabels;
        Text _roundText;

        readonly List<Thing> _things = new List<Thing>();
        Material[] _padMaterials;
        Material _beamMaterial, _barrierFill;
        double _nextBeatTime;
        int _beatIndex;
        float _standHead = 1.7f;
        float _time;
        readonly float[] _punchAt = { -9f, -9f };
        int _missLogs;

        public int Punched { get; private set; }
        public int Pads { get; private set; }
        public int Dodged { get; private set; }
        public int Obstacles { get; private set; }
        public int Bumps { get; private set; }

        protected override void Build()
        {
            PlaceCamera(FirstPersonAt, FirstPersonLook);
            _padMaterials = new[] { Outdoor.Paint(PadColors[0], 0.3f), Outdoor.Paint(PadColors[1], 0.3f), Outdoor.Paint(PadColors[2], 0.5f) };
            _beamMaterial = Outdoor.Paint(new Color(1f, 0.55f, 0.15f), 0.35f);
            _barrierFill = Outdoor.Glass(new Color(0.25f, 0.55f, 0.95f), 0.75f, 0.3f);
            Ring();
            Partner();
            Bars();
            BuildVersus();
        }

        static readonly Vector3 FirstPersonAt = new Vector3(0f, 1.7f, -1.1f), FirstPersonLook = new Vector3(0f, 1.5f, 3f);

        protected override void OnPlayersChosen()
        {
            Versus = PlayerCount > 1;
            ShowVersus(Versus);
            if (!Versus) PlaceCamera(FirstPersonAt, FirstPersonLook);
        }

        protected override void OnRoundStart()
        {
            _missLogs = 0;
            ArcadeSfx.Crowd(0.22f);
            if (Versus) { StartVersus(); StartBouts(); return; }
            foreach (var t in _things) Remove(t);
            _things.Clear();
            Punched = Pads = Dodged = Obstacles = Bumps = 0;
            _partnerEnergy = _playerEnergy = 1f;
            _time = 0f;
            _beatIndex = 0;
            // The first beat after a short wait, on the music's own beat, so the pads land on the drum.
            double music = ArcadeSfx.MusicTime;
            double beat = ArcadeSfx.Beat;
            _nextBeatTime = System.Math.Ceiling((music + 2.5) / beat) * beat - music;
            StartBouts();
        }

        protected override void OnAnyFrame(float dt)
        {
            if (Versus) { UpdateBoxers(dt); return; }
            UpdatePartner(dt);
            // Standing head height: the beams are set against it, so any player has to duck the same amount.
            if (Body.Visible && Body.Rise > -0.08f) _standHead = Mathf.Lerp(_standHead, Body.Head.y, 1f - Mathf.Exp(-dt / 1.5f));
        }

        protected override void OnPlay(float dt)
        {
            if (Versus) { PlayVersus(dt); return; }
            _time += dt;
            UpdateBouts();
            // A punch is remembered for a moment: on a phone the fast part of a punch may come a frame before the pad.
            for (int side = 0; side < 2; side++)
                if (Body.ForwardSpeed(side) > 0.6f || Body.HandSpeed(side).magnitude > 1.0f) _punchAt[side] = Time.time;
            float progress = Mathf.Clamp01(PlayTime / RoundLength);
            // Things are planned for a beat; they are sent Travel seconds before it, so they arrive on it.
            float beat = ArcadeSfx.Beat;
            while (_time + Travel >= _nextBeatTime)
            {
                // Nothing is thrown in the breaks between rounds (or in the moment at the end).
                float boutTime = (float)_nextBeatTime - _bout * _boutLength;
                bool restingThen = _finale || (float)_nextBeatTime >= _boutLength * Bouts - 0.2f || (_bout > 0 && boutTime < BreakSeconds);
                if (!restingThen) Plan((float)_nextBeatTime, progress);
                _beatIndex++;
                // The technician waits two beats early in each round; the attacker comes on every beat.
                bool slow = CurrentStyle != Style.Attacker && (_time - _bout * _boutLength) < _boutLength * 0.35f;
                _nextBeatTime += beat * (slow ? 2f : 1f);
            }

            for (int i = _things.Count - 1; i >= 0; i--)
            {
                var t = _things[i];
                float left = t.arrive - _time;
                float k = 1f - left / Travel;
                float z = Mathf.LerpUnclamped(SpawnZ, HitZ, k);
                Vector3 position = new Vector3(t.target.x, t.target.y, z);
                t.transform.position = position;
                if (t.kind == Kind.Pad)
                {
                    t.transform.GetChild(0).Rotate(0f, 0f, dt * 90f, Space.Self);
                    // The ring on the hit plane shows where the pad will arrive, and lights up as it comes.
                    float glow = Mathf.Clamp01(k);
                    t.marker.localScale = Vector3.one * Mathf.Lerp(0.6f, 0.34f, glow);
                   
                    Neon.Tint(t.markerMaterial, PadColors[t.colour], 0.3f + glow * 1.8f);
                    if (!t.resolved && left < 0.4f && left > -0.3f) TryPunch(t, left);
                    if (!t.resolved && left <= -0.3f)
                    {
                        t.resolved = true;
                        BreakCombo();
                        Popup("PROMAŠAJ", t.target, new Color(1f, 1f, 1f, 0.8f), 44, 0.6f);
                        // Why it was missed, for tuning from the phone's log (the first ones of each round).
                        if (_missLogs++ < 12)
                            FileLog.Write($"[Box] Pad missed at ({t.target.x:0.00}, {t.target.y:0.00}): nearest hand {t.nearest:0.00} m (reach {ReachRadius}), fastest forward {t.fastForward:0.0} m/s, across {t.fastAcross:0.0} m/s, body seen {Body.Visible}");
                    }
                }
                else if (!t.resolved && left <= 0f)
                {
                    t.resolved = true;
                    CheckObstacle(t);
                }
                if ((t.resolved && t.kind == Kind.Pad && left < -0.3f) || left < -0.6f)
                {
                    Remove(t);
                    _things.RemoveAt(i);
                }
            }
        }

        void Plan(float arrive, float progress)
        {
            float roll = Random.value;
            var style = CurrentStyle;
            // The attacker swings at the head every few beats (a bar to duck); the defender hides behind walls.
            int every = style == Style.Attacker ? 3 : 4;
            bool obstacle = PlayTime > 4f && _beatIndex % every == every - 1 && roll < Mathf.Lerp(0.6f, 0.9f, progress);
            if (obstacle)
            {
                float which = Random.value;
                float beams = style == Style.Attacker ? 0.75f : style == Style.Defender ? 0.2f : 0.45f;
                Spawn(which < beams ? Kind.Beam : which < beams + (1f - beams) * 0.5f ? Kind.LeftWall : Kind.RightWall, arrive, 0f);
                return;
            }
            if (style == Style.Defender && roll < 0.55f)
            {
                // A quick one-two: left then right (or the other way) half a beat apart.
                float first = Random.value < 0.5f ? -1f : 1f;
                Spawn(Kind.Pad, arrive, first);
                Spawn(Kind.Pad, arrive + ArcadeSfx.Beat * 0.5f, -first);
                return;
            }
            float pairs = style == Style.Attacker ? 0.45f : progress > 0.5f ? 0.3f : 0f;
            int count = roll < pairs ? 2 : 1;
            for (int i = 0; i < count; i++) Spawn(Kind.Pad, arrive, count == 2 ? (i == 0 ? -1f : 1f) : (Random.value < 0.5f ? -1f : 1f));
        }

        void Spawn(Kind kind, float arrive, float side)
        {
            var t = new Thing { kind = kind, arrive = arrive, spawn = _time, alive = true };
            float centre = Body.Visible ? Mathf.Clamp(Body.Shoulders.x, -1.2f, 1.2f) : 0f;
            float shoulderY = Body.Visible ? Body.Shoulders.y : 1.45f;
            switch (kind)
            {
                case Kind.Pad:
                    Pads++;
                    t.colour = side < 0f ? 0 : 1;
                    if (Random.value < 0.08f) t.colour = 2;
                    // Pads come where a punch lands: in front of a shoulder, a little out or up.
                    t.target = new Vector3(centre + side * Random.Range(0.18f, 0.5f), shoulderY + Random.Range(-0.12f, 0.3f), HitZ);
                    // A round target pad: a coloured cushion with a pale ring and centre.
                    var root = new GameObject("Pad").transform;
                    root.SetParent(transform, false);
                    var spin = new GameObject("Spin").transform;
                    spin.SetParent(root, false);
                    var disc = Outdoor.Solid("Cushion", Neon.Cylinder, _padMaterials[t.colour], spin, Vector3.zero, new Vector3(PadRadius * 2f, 0.06f, PadRadius * 2f), Quaternion.Euler(90f, 0f, 0f));
                    var colour = Outdoor.Paint(Color.Lerp(PadColors[t.colour], Color.white, 0.45f) * 0.8f, 0.1f);
                    Outdoor.Solid("Ring", Neon.Ring, colour, spin, new Vector3(0f, 0f, -0.065f), Vector3.one * (PadRadius * 0.95f), null, false);
                    Outdoor.Solid("Centre", Neon.Cylinder, colour, spin, new Vector3(0f, 0f, -0.04f), new Vector3(PadRadius * 0.6f, 0.04f, PadRadius * 0.6f), Quaternion.Euler(90f, 0f, 0f), false);
                    t.transform = root;
                    Throw(side);
                    t.markerMaterial = Neon.Additive(PadColors[t.colour], 1f, Texture2D.whiteTexture);
                    t.marker = Neon.Shape("Marker", Neon.ThinRing, t.markerMaterial, transform).transform;
                    t.marker.position = t.target;
                    break;
                case Kind.Beam:
                    Obstacles++;
                    // The beam's lower edge is a quarter metre under the standing head: duck under it.
                    t.target = new Vector3(0f, _standHead, HitZ);
                    t.transform = Bar();
                    break;
                default:
                    Obstacles++;
                    // The wall covers the player's side; its edge is a little past where the head is now.
                    float dir = kind == Kind.LeftWall ? -1f : 1f;
                    float edge = centre - dir * 0.1f;
                    t.target = new Vector3(edge + dir * 1.5f, 1.4f, HitZ);
                    t.transform = Barrier("Wall", new Vector2(3f, 2.8f));
                    break;
            }
            _things.Add(t);
        }

        /// <summary>A padded wall: a soft blue block with white piping.</summary>
        Transform Barrier(string name, Vector2 size)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            Outdoor.Solid("Pad", Neon.Cube, _barrierFill, root, Vector3.zero, new Vector3(size.x, size.y, 0.3f), null, false);
            var piping = Outdoor.Paint(Color.white, 0.4f);
            Outdoor.Solid("Edge", Neon.Cube, piping, root, new Vector3(0f, size.y * 0.5f, 0f), new Vector3(size.x + 0.04f, 0.06f, 0.34f), null, false);
            Outdoor.Solid("Edge", Neon.Cube, piping, root, new Vector3(0f, -size.y * 0.5f, 0f), new Vector3(size.x + 0.04f, 0.06f, 0.34f), null, false);
            for (int i = -2; i <= 2; i++)
                Outdoor.Solid("Seam", Neon.Cube, piping, root, new Vector3(i * size.x / 5f, 0f, -0.16f), new Vector3(0.03f, size.y, 0.02f), null, false);
            return root;
        }

        /// <summary>A padded bar at head height, orange with white stripes, with a post at each end.</summary>
        Transform Bar()
        {
            var root = new GameObject("Bar").transform;
            root.SetParent(transform, false);
            Outdoor.Solid("Foam", Neon.Cylinder, _beamMaterial, root, Vector3.zero, new Vector3(0.3f, 3f, 0.3f), Quaternion.Euler(0f, 0f, 90f));
            var white = Outdoor.Paint(Color.white, 0.4f);
            for (int i = -4; i <= 4; i++)
                Outdoor.Solid("Stripe", Neon.Cylinder, white, root, new Vector3(i * 0.6f, 0f, 0f), new Vector3(0.31f, 0.06f, 0.31f), Quaternion.Euler(0f, 0f, 90f), false);
            return root;
        }

        // ---------- The ring and the sparring partner ----------

        void Ring()
        {
            var ring = new GameObject("Ring").transform;
            ring.SetParent(transform, false);
            Outdoor.Solid("Mat", Neon.Cube, Outdoor.Painted(CanvasTexture(), Color.white, 0.12f), ring, new Vector3(0f, 0.05f, 2.2f), new Vector3(7f, 0.1f, 7f), null, false);
            Outdoor.Solid("Apron", Neon.Cube, Outdoor.Paint(Color.white, 0.2f), ring, new Vector3(0f, 0.02f, 2.2f), new Vector3(7.6f, 0.04f, 7.6f), null, false);
            var corners = new[] { new Vector3(-3.4f, 0f, -1.3f), new Vector3(3.4f, 0f, -1.3f), new Vector3(-3.4f, 0f, 5.7f), new Vector3(3.4f, 0f, 5.7f) };
            var red = Outdoor.Paint(new Color(0.9f, 0.2f, 0.2f), 0.4f);
            var blue = Outdoor.Paint(new Color(0.2f, 0.4f, 0.9f), 0.4f);
            for (int i = 0; i < corners.Length; i++)
            {
                Outdoor.Solid("Post", Neon.Cylinder, Outdoor.Paint(new Color(0.85f, 0.87f, 0.9f), 0.6f), ring, corners[i] + Vector3.up * 0.8f, new Vector3(0.12f, 0.8f, 0.12f));
                Outdoor.Solid("Corner Pad", Neon.Cube, i % 3 == 0 ? red : blue, ring, corners[i] + Vector3.up * 1.0f, new Vector3(0.22f, 1.2f, 0.22f));
            }
            var ropes = new[] { Outdoor.Paint(new Color(0.62f, 0.08f, 0.08f), 0.4f), Outdoor.Paint(new Color(0.8f, 0.8f, 0.78f), 0.4f), Outdoor.Paint(new Color(0.08f, 0.16f, 0.42f), 0.4f) };
            var steel = Outdoor.Paint(new Color(0.55f, 0.57f, 0.6f), 0.7f);
            foreach (float height in new[] { 0.55f, 0.95f, 1.35f })
                for (int i = 0; i < 4; i++)
                {
                    // Ropes on the far side and the two sides; none in front of the camera.
                    if (i == 0) continue;
                    Vector3 a = corners[i == 1 ? 0 : i == 2 ? 1 : 2], b = corners[i == 1 ? 2 : i == 2 ? 3 : 3];
                    var rope = ropes[height < 0.6f ? 2 : height < 1f ? 1 : 0];
                    // A rope sags a little between the posts: eight short pieces, and a steel turnbuckle at each end.
                    const int pieces = 8;
                    Vector3 On(float t) => Vector3.Lerp(a, b, t) + Vector3.up * (height - Mathf.Sin(t * Mathf.PI) * 0.035f);
                    for (int k = 0; k < pieces; k++)
                    {
                        Vector3 from = On(k / (float)pieces), to = On((k + 1f) / pieces), d = to - from;
                        Outdoor.Solid("Rope", Neon.Cylinder, rope, ring, (from + to) * 0.5f, new Vector3(0.045f, d.magnitude * 0.505f, 0.045f), Quaternion.FromToRotation(Vector3.up, d.normalized), false);
                    }
                    foreach (float t in new[] { 0.03f, 0.97f })
                        Outdoor.Solid("Turnbuckle", Neon.Cylinder, steel, ring, On(t), new Vector3(0.06f, 0.09f, 0.06f), Quaternion.FromToRotation(Vector3.up, (b - a).normalized), false);
                }
        }

        /// <summary>A worn blue-grey canvas: weave, scuffs, darker seams and our own name in the middle ring.</summary>
        static Texture2D CanvasTexture()
        {
            return Scenery.Texture("Canvas", 1024, 1024, (u, v) =>
            {
                float wear = Mathf.PerlinNoise(u * 5f + 3f, v * 5f) * 0.6f + Mathf.PerlinNoise(u * 19f, v * 17f + 9f) * 0.4f;
                float weave = Mathf.PerlinNoise(u * 420f, v * 420f);
                float scuff = Mathf.PerlinNoise(u * 60f + v * 25f, v * 6f + 40f);
                Color c = Color.Lerp(new Color(0.2f, 0.3f, 0.42f), new Color(0.32f, 0.42f, 0.53f), wear) * Mathf.Lerp(0.88f, 1.08f, weave);
                if (scuff > 0.72f) c = Color.Lerp(c, new Color(0.17f, 0.2f, 0.25f), (scuff - 0.72f) * 2.5f);
                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                if (Mathf.Abs(r - 0.24f) < 0.008f || Mathf.Abs(r - 0.265f) < 0.002f) c = Color.Lerp(c, new Color(0.8f, 0.8f, 0.78f), 0.6f + wear * 0.3f);
                if (Mathf.Abs(u - 0.33f) < 0.0012f || Mathf.Abs(u - 0.67f) < 0.0012f) c *= 0.7f;
                return c;
            });
        }

        /// <summary>A see-through coral figure that bobs, follows the player a little and throws the pads.</summary>
        void Partner()
        {
            _partner = new GameObject("Partner").transform;
            _partner.SetParent(transform, false);
            _partner.localPosition = new Vector3(0f, 0f, PartnerZ);
            var person = Opponent(1);
            if (person != null)
            {
                // A real sparring partner, facing the player, holding the pads up (the pads fly from it).
                person.transform.SetParent(_partner, false);
                person.transform.localPosition = Vector3.zero;
                person.transform.localRotation = Quaternion.identity;
                PoseCharacter.FaceForward(person);
                person.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * person.transform.localRotation;
                return;
            }
            var glass = Outdoor.Paint(new Color(1f, 0.45f, 0.4f), 0.35f);
            _partnerBody = new GameObject("Body").transform;
            _partnerBody.SetParent(_partner, false);
            Neon.Shape("Torso", Neon.Sphere, glass, _partnerBody).transform.localPosition = new Vector3(0f, 1.25f, 0f);
            _partnerBody.GetChild(0).localScale = new Vector3(0.55f, 0.75f, 0.32f);
            var head = Neon.Shape("Head", Neon.Sphere, glass, _partnerBody).transform;
            head.localPosition = new Vector3(0f, 1.82f, 0f);
            head.localScale = new Vector3(0.28f, 0.32f, 0.28f);
            foreach (float x in new[] { -0.14f, 0.14f })
            {
                var leg = Neon.Shape("Leg", Neon.Cylinder, glass, _partnerBody).transform;
                leg.localPosition = new Vector3(x, 0.45f, 0f);
                leg.localScale = new Vector3(0.16f, 0.45f, 0.16f);
            }
            for (int side = 0; side < 2; side++)
            {
                _partnerArms[side] = Neon.Shape("Arm", Neon.Cylinder, glass, _partnerBody).transform;
                var fist = new GameObject("Fist").transform;
                fist.SetParent(_partnerBody, false);
                Outdoor.Solid("Glove", Neon.Sphere, Outdoor.Paint(new Color(0.95f, 0.25f, 0.25f), 0.6f), fist, Vector3.zero, new Vector3(0.2f, 0.2f, 0.24f));
                _partnerFists[side] = fist;
            }
        }

        /// <summary>The partner's arm on the pad's side punches out, as if throwing it.</summary>
        void Throw(float side) => _throwAt[side < 0f ? 0 : 1] = Time.time;

        void Bars()
        {
            (Image fill, Text label) Bar(string name, float x, Color color, bool right)
            {
                var back = Look.HudPill(ScreenRoot, name, 20f);
                UiKit.Place(back.rectTransform, new Vector2(0.5f, 1f), new Vector2(x, -66f), new Vector2(280f, 52f));
                var track = Look.Image(back.transform, "Track", Look.Round, new Color(1f, 1f, 1f, 0.2f), true);
                Look.Radius(track, 12f);
                UiKit.Place(track.rectTransform, new Vector2(right ? 1f : 0f, 0.5f), new Vector2(right ? -14f : 14f, 0f), new Vector2(150f, 22f));
                var fill = Look.Image(track.transform, "Fill", Look.Round, color, true);
                Look.Radius(fill, 12f);
                fill.rectTransform.anchorMin = Vector2.zero;
                fill.rectTransform.anchorMax = Vector2.one;
                fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
                fill.rectTransform.pivot = new Vector2(right ? 1f : 0f, 0.5f);
                var label = Look.Text(back.transform, name, 24, Color.white, right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                UiKit.Place(label.rectTransform, new Vector2(right ? 0f : 1f, 0.5f), new Vector2(right ? 14f : -14f, 0f), new Vector2(100f, 40f));
                return (fill, label);
            }
            var you = Bar("TI", -330f, Look.Green, false);
            var partner = Bar("SJENA", 330f, Look.Coral, true);
            _playerBar = you.fill;
            _partnerBar = partner.fill;
            _barLabels = new[] { you.label, partner.label };
            var round = Look.HudPill(ScreenRoot, "Round", 20f);
            UiKit.Place(round.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(200f, 46f));
            _roundText = Look.Text(round.transform, "RUNDA 1", 24, Color.white);
            UiKit.Fill(_roundText.rectTransform);
        }

        void UpdatePartner(float dt)
        {
            if (_partner == null) return;
            // Follows the player a little and bounces on the toes.
            float target = Body.Visible ? Mathf.Clamp(Body.Shoulders.x, -1.2f, 1.2f) * 0.6f : 0f;
            _partnerX = Mathf.Lerp(_partnerX, target, 1f - Mathf.Exp(-dt / 0.6f));
            _partner.localPosition = new Vector3(_partnerX, Mathf.Abs(Mathf.Sin(Time.time * 5f)) * 0.04f, PartnerZ);
            AnimatePartner();
            for (int side = 0; side < 2 && _partnerBody != null; side++)
            {
                float x = side == 0 ? -1f : 1f;
                // Seen from the player: the partner's own right is on the player's left.
                Vector3 shoulder = new Vector3(x * 0.3f, 1.55f, 0f);
                float punch = Mathf.Clamp01(1f - (Time.time - _throwAt[side]) / 0.3f);
                Vector3 guard = new Vector3(x * 0.22f, 1.6f, -0.3f);
                Vector3 fist = Vector3.Lerp(guard, new Vector3(x * 0.2f, 1.55f, -0.75f), Mathf.Sin(punch * Mathf.PI));
                _partnerFists[side].localPosition = fist;
                var arm = _partnerArms[side];
                Vector3 d = fist - shoulder;
                arm.localPosition = (shoulder + fist) * 0.5f;
                arm.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                arm.localScale = new Vector3(0.11f, d.magnitude * 0.5f, 0.11f);
            }
            _partnerBar.rectTransform.localScale = new Vector3(Mathf.Lerp(_partnerBar.rectTransform.localScale.x, _partnerEnergy, 1f - Mathf.Exp(-dt / 0.1f)), 1f, 1f);
            _playerBar.rectTransform.localScale = new Vector3(Mathf.Lerp(_playerBar.rectTransform.localScale.x, _playerEnergy, 1f - Mathf.Exp(-dt / 0.1f)), 1f, 1f);
        }

        void PartnerHit(float amount)
        {
            _partnerEnergy -= amount;
            _boutGiven += amount;
            if (_partnerEnergy > 0f) return;
            // Knocked down: a bonus; the partner falls, gets up with fresh breath and the round goes on.
            _knockDowns++;
            _partnerEnergy = 1f;
            _fallAt = Time.time;
            AddScore(100, new Vector3(_partnerX, 2.1f, PartnerZ - 1f), Look.Yellow, "K.O.! +100");
            ShowBanner("K.O.!", Look.Orange, 1.2f);
            ArcadeSfx.Play(ArcadeSfx.Sting, 0.7f);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 0.9f);
            FileLog.Write($"[Box] Partner knocked down in round {_bout + 1}");
        }

        void TryPunch(Thing t, float left)
        {
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = Body.Hand(side);
                float distance = Vector2.Distance(new Vector2(hand.x, hand.y), new Vector2(t.target.x, t.target.y));
                t.nearest = Mathf.Min(t.nearest, distance);
                t.fastForward = Mathf.Max(t.fastForward, Body.ForwardSpeed(side));
                t.fastAcross = Mathf.Max(t.fastAcross, Body.HandSpeed(side).magnitude);
                if (distance > ReachRadius) continue;
                // A straight punch shows as the hand moving towards the camera; a hook as fast movement in the picture.
                // A punch a moment ago counts too, and so does a fist already held out at the pad when it arrives.
                bool punch = Time.time - _punchAt[side] < 0.25f || (Mathf.Abs(left) < 0.12f && distance < PadRadius + 0.1f && Body.Forward(side) > 0.25f);
                if (!punch) continue;
                t.resolved = true;
                Pose.PoseRecorder.Action("punch");
                Punched++;
                AddCombo();
                bool perfect = Mathf.Abs(left) < 0.14f;
                int points = (t.colour == 2 ? 30 : 10) + (perfect ? 10 : 0) + 2 * Mathf.Min(Combo, 10);
                AddScore(points, t.target, PadColors[t.colour], perfect ? $"SAVRŠENO +{points}" : null);
                float forward = Body.ForwardSpeed(side), across = Body.HandSpeed(side).magnitude;
                Landed(0, side, Mathf.Max(forward, across), t.target, PadColors[t.colour]);
                PartnerHit(perfect ? 0.1f : 0.07f);
                // A straight punch sounds like a jab (left) or a cross (right), a sideways one like a hook.
                ArcadeSfx.Play(forward >= across * 0.6f ? (side == 0 ? ArcadeSfx.Jab : ArcadeSfx.Cross) : ArcadeSfx.Hook, 0.9f, Random.Range(0.95f, 1.1f));
                if (perfect) ArcadeSfx.Play(ArcadeSfx.Pop, 0.5f, 1.3f);
                Burst(t.target, PadColors[t.colour], 30, 3.5f, 0.07f);
                Shake(0.05f);
                if (Combo > 0 && Combo % 10 == 0)
                {
                    ArcadeSfx.Play(ArcadeSfx.Combo, 0.6f);
                }
                t.transform.gameObject.SetActive(false);
                t.marker.gameObject.SetActive(false);
                return;
            }
        }

        void CheckObstacle(Thing t)
        {
            Vector3 head = Body.Head;
            bool hit;
            // Ducking about 16 cm is enough (MediaPipe sees a duck smaller than it is).
            if (t.kind == Kind.Beam) hit = head.y > t.target.y - 0.16f;
            else
            {
                float dir = t.kind == Kind.LeftWall ? -1f : 1f;
                float edge = t.target.x - dir * 1.5f;
                hit = (head.x - edge) * dir > -0.12f;
            }
            if (!Body.Visible) hit = false;
            FileLog.Write($"[Box] {t.kind} {(hit ? "hit the player" : "dodged")}: head ({head.x:0.00}, {head.y:0.00}), standing head {_standHead:0.00}, rise {Body.Rise:0.00}");
            if (hit)
            {
                Bumps++;
                BreakCombo();
                _boutTaken += 0.15f;
                _chain[0] = 0;
                AddScore(-20, head, Look.Coral, "AU! -20");
                _playerEnergy = Mathf.Max(0.05f, _playerEnergy - 0.15f);
                ArcadeSfx.Play(ArcadeSfx.Thud, 1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
                FlashScreen(Look.Coral, 0.4f);
                Shake(0.14f);
            }
            else
            {
                Dodged++;
                AddScore(15, head + Vector3.up * 0.3f, Look.Green, t.kind == Kind.Beam ? "SAGNUO SE! +15" : "IZMAKNUO! +15");
                ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.6f, 1.2f);
            }
        }

        void Remove(Thing t)
        {
            if (t.transform != null) Destroy(t.transform.gameObject);
            if (t.marker != null) Destroy(t.marker.gameObject);
            if (t.markerMaterial != null) Destroy(t.markerMaterial);
        }

        protected override void OnRoundEnd()
        {
            foreach (var t in _things) Remove(t);
            _things.Clear();
            if (!_finale && !(Versus && _knockOut >= 0)) EndBout();
            ArcadeSfx.Crowd(0.1f);
            if (Versus) EndVersus();
            else FileLog.Write($"[Box] Match: pads {Punched}/{Pads}, obstacles dodged {Dodged}/{Obstacles}, bumps {Bumps}, rounds {_boutsWon[0]}:{_boutsWon[1]}, knock-downs {_knockDowns}, {MatchStats(0)}");
        }

        // The simulated player for the editor test.
        public Vector3? BotHand(int side)
        {
            Thing next = null;
            foreach (var t in _things)
                if (t.kind == Kind.Pad && !t.resolved && (t.target.x > Body.Shoulders.x) == (side == 1) && (next == null || t.arrive < next.arrive))
                    next = t;
            if (next == null) return null;
            float left = next.arrive - _time;
            if (left > 0.45f) return new Vector3(next.target.x, next.target.y - 0.25f, 0f);
            // Punch: forward (negative z asks the simulator for a straight arm) at the pad.
            return new Vector3(next.target.x, next.target.y, left < 0.2f ? -1f : 0f);
        }

        public float? BotStep()
        {
            foreach (var t in _things)
                if ((t.kind == Kind.LeftWall || t.kind == Kind.RightWall) && !t.resolved && t.arrive - _time < 0.9f)
                {
                    float dir = t.kind == Kind.LeftWall ? -1f : 1f;
                    return t.target.x - dir * 1.5f - dir * 0.45f;
                }
            return 0f;
        }

        public float BotLift()
        {
            foreach (var t in _things)
                if (t.kind == Kind.Beam && !t.resolved && t.arrive - _time < 0.6f) return -0.4f;
            return 0f;
        }

        public bool TestPassed(out string summary)
        {
            if (Versus) return VersusPassed(out summary);
            summary = $"pads punched {Punched}/{Pads}, obstacles dodged {Dodged}/{Obstacles}, bumps {Bumps}, best combo {BestCombo}, rounds {_boutsWon[0]}:{_boutsWon[1]}, round reached {_bout + 1}, {MatchStats(0)}";
            int met = Dodged + Bumps;
            return Pads > 5 && Punched >= Pads * 0.6f && met > 0 && Dodged >= met * 0.6f && _bout == Bouts - 1 && _bestChain[0] >= 2;
        }
    }
}
