using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Neon boks: glowing pads fly in on the beat of the music and are punched when they arrive.
    /// Beams at head height must be ducked under, and walls on one side dodged by leaning or stepping away.
    /// </summary>
    public sealed class BoxGame : ArcadeGame, IBotGame
    {
        const float SpawnZ = 14f, HitZ = 0.35f, Travel = 1.6f;
        const float PadRadius = 0.2f, ReachRadius = 0.34f;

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
        }

        protected override string Title => "NEON BOKS";
        protected override string HowTo =>
            "Udari jastučiće kad dolete do tebe, u ritmu glazbe.\nIspod narančaste grede se sagni,\na zid izbjegni korakom ili nagibom u stranu.";
        protected override Color Accent => Neon.Magenta;
        protected override Color[] HandColors => new[] { Neon.Cyan, Neon.Magenta };

        readonly List<Thing> _things = new List<Thing>();
        Material[] _padMaterials;
        Material _beamMaterial, _barrierFill;
        double _nextBeatTime;
        int _beatIndex;
        float _standHead = 1.7f;
        float _time;

        public int Punched { get; private set; }
        public int Pads { get; private set; }
        public int Dodged { get; private set; }
        public int Obstacles { get; private set; }
        public int Bumps { get; private set; }

        protected override void Build()
        {
            _padMaterials = new[] { Neon.Solid(Neon.Cyan, 1.6f, 0.9f), Neon.Solid(Neon.Magenta, 1.6f, 0.9f), Neon.Solid(Neon.Yellow, 2f, 0.9f) };
            _beamMaterial = Neon.Glow(Neon.Orange, 3f);
            _barrierFill = Neon.Fade(new Color(1f, 0.35f, 0.05f, 0.28f));
            Stage.Speed = 4f;
        }

        protected override void OnRoundStart()
        {
            foreach (var t in _things) Remove(t);
            _things.Clear();
            Punched = Pads = Dodged = Obstacles = Bumps = 0;
            _time = 0f;
            _beatIndex = 0;
            // The first beat after a short wait, on the music's own beat, so the pads land on the drum.
            double music = ArcadeSfx.MusicTime;
            double beat = ArcadeSfx.Beat;
            _nextBeatTime = System.Math.Ceiling((music + 2.5) / beat) * beat - music;
        }

        protected override void OnAnyFrame(float dt)
        {
            // Standing head height: the beams are set against it, so any player has to duck the same amount.
            if (Body.Visible && Body.Rise > -0.08f) _standHead = Mathf.Lerp(_standHead, Body.Head.y, 1f - Mathf.Exp(-dt / 1.5f));
        }

        protected override void OnPlay(float dt)
        {
            _time += dt;
            float progress = Mathf.Clamp01(PlayTime / RoundSeconds);
            // Things are planned for a beat; they are sent Travel seconds before it, so they arrive on it.
            float beat = ArcadeSfx.Beat;
            while (_time + Travel >= _nextBeatTime)
            {
                Plan((float)_nextBeatTime, progress);
                _beatIndex++;
                _nextBeatTime += beat * (progress < 0.35f ? 2f : 1f);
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
                    t.transform.GetChild(0).Rotate(0f, dt * 120f, 0f, Space.Self);
                    // The ring on the hit plane shows where the pad will arrive, and lights up as it comes.
                    float glow = Mathf.Clamp01(k);
                    t.marker.localScale = Vector3.one * Mathf.Lerp(0.6f, 0.34f, glow);
                    t.markerMaterial.SetColor("_BaseColor", Neon.Bright(Neon.Palette[t.colour], 0.3f + glow * 1.8f));
                    if (!t.resolved && left < 0.35f && left > -0.3f) TryPunch(t, left);
                    if (!t.resolved && left <= -0.3f)
                    {
                        t.resolved = true;
                        BreakCombo();
                        Popup("PROMAŠAJ", t.target, new Color(1f, 1f, 1f, 0.8f), 44, 0.6f);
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
            bool obstacle = PlayTime > 6f && _beatIndex % 4 == 3 && roll < Mathf.Lerp(0.5f, 0.85f, progress);
            if (obstacle)
            {
                float which = Random.value;
                Spawn(which < 0.45f ? Kind.Beam : which < 0.72f ? Kind.LeftWall : Kind.RightWall, arrive, 0f);
                return;
            }
            int count = progress > 0.5f && roll < 0.3f ? 2 : 1;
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
                    var root = new GameObject("Pad").transform;
                    root.SetParent(transform, false);
                    var disc = Neon.Shape("Disc", Neon.Cylinder, _padMaterials[t.colour], root);
                    disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    disc.transform.localScale = new Vector3(PadRadius * 2f, 0.05f, PadRadius * 2f);
                    var rim = Neon.Shape("Rim", Neon.Ring, Neon.Glow(Neon.Palette[t.colour], 3f), root);
                    rim.transform.localScale = Vector3.one * (PadRadius + 0.03f);
                    var halo = Neon.Shape("Halo", Neon.Quad, Neon.Additive(Neon.Palette[t.colour], 1.3f), root);
                    halo.transform.localScale = Vector3.one * 1.1f;
                    halo.AddComponent<FaceCamera>();
                    t.transform = root;
                    t.markerMaterial = Neon.Additive(Neon.Palette[t.colour], 1f, Texture2D.whiteTexture);
                    t.marker = Neon.Shape("Marker", Neon.ThinRing, t.markerMaterial, transform).transform;
                    t.marker.position = t.target;
                    break;
                case Kind.Beam:
                    Obstacles++;
                    // The beam's lower edge is a quarter metre under the standing head: duck under it.
                    t.target = new Vector3(0f, _standHead - 0.2f + 0.15f, HitZ);
                    t.transform = Barrier("Beam", new Vector2(6f, 0.3f));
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

        /// <summary>A see-through orange panel with glowing edges.</summary>
        Transform Barrier(string name, Vector2 size)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            var fill = Neon.Shape("Fill", Neon.Quad, _barrierFill, root).transform;
            fill.localScale = new Vector3(size.x, size.y, 1f);
            const float edge = 0.07f;
            foreach (var (position, scale) in new[]
            {
                (new Vector3(0f, size.y * 0.5f, 0f), new Vector3(size.x + edge, edge, edge)),
                (new Vector3(0f, -size.y * 0.5f, 0f), new Vector3(size.x + edge, edge, edge)),
                (new Vector3(size.x * 0.5f, 0f, 0f), new Vector3(edge, size.y, edge)),
                (new Vector3(-size.x * 0.5f, 0f, 0f), new Vector3(edge, size.y, edge)),
            })
            {
                var bar = Neon.Shape("Edge", Neon.Cube, _beamMaterial, root).transform;
                bar.localPosition = position;
                bar.localScale = scale;
            }
            return root;
        }

        void TryPunch(Thing t, float left)
        {
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = Body.Hand(side);
                float distance = Vector2.Distance(new Vector2(hand.x, hand.y), new Vector2(t.target.x, t.target.y));
                if (distance > ReachRadius) continue;
                // A straight punch shows as the hand moving towards the camera; a hook as fast movement in the picture.
                bool punch = Body.ForwardSpeed(side) > 0.9f || Body.HandSpeed(side).magnitude > 1.4f;
                if (!punch) continue;
                t.resolved = true;
                Punched++;
                AddCombo();
                bool perfect = Mathf.Abs(left) < 0.14f;
                int points = (t.colour == 2 ? 30 : 10) + (perfect ? 10 : 0) + 2 * Mathf.Min(Combo, 10);
                AddScore(points, t.target, Neon.Palette[t.colour], perfect ? $"SAVRŠENO +{points}" : null);
                ArcadeSfx.Play(ArcadeSfx.Hit, 0.9f, Random.Range(0.95f, 1.1f));
                if (perfect) ArcadeSfx.Play(ArcadeSfx.Pop, 0.5f, 1.3f);
                Burst(t.target, Neon.Palette[t.colour], 36, 3.5f);
                Shake(0.05f);
                Stage.Flash(0.4f);
                if (Combo > 0 && Combo % 10 == 0)
                {
                    ShowBanner($"NIZ x{Combo}!", Neon.Yellow, 0.8f);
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
            if (t.kind == Kind.Beam) hit = head.y + 0.05f > t.target.y - 0.15f;
            else
            {
                float dir = t.kind == Kind.LeftWall ? -1f : 1f;
                float edge = t.target.x - dir * 1.5f;
                hit = (head.x - edge) * dir > -0.12f;
            }
            if (!Body.Visible) hit = false;
            if (hit)
            {
                Bumps++;
                BreakCombo();
                AddScore(-20, head, Neon.Red, "AU! -20");
                ArcadeSfx.Play(ArcadeSfx.Thud, 1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.6f);
                FlashScreen(Neon.Red, 0.45f);
                Shake(0.14f);
            }
            else
            {
                Dodged++;
                AddScore(15, head + Vector3.up * 0.3f, Neon.Lime, t.kind == Kind.Beam ? "SAGNUO SE! +15" : "IZMAKNUO! +15");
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
            summary = $"pads punched {Punched}/{Pads}, obstacles dodged {Dodged}/{Obstacles}, bumps {Bumps}, best combo {BestCombo}";
            return Pads > 5 && Punched >= Pads * 0.6f && Obstacles > 0 && Dodged >= Obstacles * 0.6f;
        }
    }
}
