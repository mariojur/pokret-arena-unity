using System.Collections.Generic;
using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Ritam poza: glowing figures in poses glide towards the player and land on the beat of the music.
    /// The player takes each pose as its figure lands on them. Closer is more points; a run of good poses multiplies.
    /// </summary>
    public sealed class RhythmGame : ArcadeGame, IBotGame, IMultiBot
    {
        const float StartZ = 9f, Lead = 4f;

        static readonly WallShape[] Moves =
        {
            new WallShape { name = "RUKE GORE", leftUpper = 170, leftLower = 175, rightUpper = 170, rightLower = 175 },
            new WallShape { name = "KRILA", leftUpper = 90, leftLower = 90, rightUpper = 90, rightLower = 90 },
            new WallShape { name = "DISKO", leftUpper = 150, leftLower = 155, rightUpper = 25, rightLower = 20 },
            new WallShape { name = "DISKO", leftUpper = 25, leftLower = 20, rightUpper = 150, rightLower = 155 },
            new WallShape { name = "MIŠIĆI", leftUpper = 90, leftLower = 180, rightUpper = 90, rightLower = 180 },
            new WallShape { name = "ROBOT", leftUpper = 90, leftLower = 180, rightUpper = 90, rightLower = 0 },
            new WallShape { name = "ROBOT", leftUpper = 90, leftLower = 0, rightUpper = 90, rightLower = 180 },
            new WallShape { name = "SLOVO V", leftUpper = 140, leftLower = 140, rightUpper = 140, rightLower = 140 },
            new WallShape { name = "MAŠI", leftUpper = 165, leftLower = 165, rightUpper = 10, rightLower = 10 },
            new WallShape { name = "MAŠI", leftUpper = 10, leftLower = 10, rightUpper = 165, rightLower = 165 },
            new WallShape { name = "ZVIJEZDA", leftUpper = 125, leftLower = 125, rightUpper = 125, rightLower = 125, leftThigh = 22, leftShin = 22, rightThigh = 22, rightShin = 22 },
            new WallShape { name = "ČUČANJ", leftUpper = 90, leftLower = 90, rightUpper = 90, rightLower = 90, leftThigh = 55, leftShin = -5, rightThigh = 55, rightShin = -5 },
            new WallShape { name = "RODA", leftUpper = 110, leftLower = 110, rightUpper = 110, rightLower = 110, leftThigh = 80, leftShin = 10 },
        };

        sealed class Ghost
        {
            public Transform root;
            public Material material;
            /// <summary>The real person showing this pose, when the scene has one free.</summary>
            public PoseCharacter person;
            public Vector3[] target;
            public string name;
            public float arrive, best;
            public bool judged;
        }

        protected override string Title => "RITAM POZA";
        protected override bool HandsUpIsAMove => true;
        protected override bool HandsUpWanted
        {
            get
            {
                foreach (var g in _ghosts)
                    if (!g.judged && BothHandsUpIn(g.target)) return true;
                return false;
            }
        }
        protected override string HowTo =>
            "Prozirne figure dolaze u ritmu glazbe.\nKad figura stigne do tebe, budi u istoj pozi!\nŠto točnije, to više bodova.";
        protected override Color Accent => UI.Look.Berry;
        protected override Color[] HandColors => new[] { Mine, Mine };
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Garden);

        static readonly Color Mine = new Color(0.25f, 0.7f, 1f), Ghostly = new Color(1f, 0.45f, 0.75f),
            Right = new Color(0.25f, 0.8f, 0.35f), Nearly = new Color(1f, 0.78f, 0.15f), Wrong = new Color(0.95f, 0.3f, 0.3f);

        readonly List<Ghost> _ghosts = new List<Ghost>();
        /// <summary>Real people who show the coming poses, beside the player (built into the scene by the editor).</summary>
        readonly List<PoseCharacter> _dancers = new List<PoseCharacter>();
        const float DancerX = 1.25f;

        void Release(Ghost g)
        {
            Destroy(g.root.gameObject);
            if (g.material != null) Destroy(g.material);
            if (g.person == null) return;
            g.person.pose = null;
            g.person.tint = Color.clear;
            g.person.gameObject.SetActive(false);
            _dancers.Add(g.person);
        }
        double _musicStart;
        float _nextBeat;
        int _planned, _lastBeat = -1;
        float _centre;
        Transform _floorRing;
        Material _floorRingMaterial;

        public int Judged { get; private set; }
        public int Good { get; private set; }
        public float FitSum { get; private set; }

        float Now => (float)(ArcadeSfx.MusicTime - _musicStart);

        protected override void Build()
        {
            for (int n = 1; n <= 5; n++)
            {
                var person = TakeCharacter("Opponent " + n);
                if (person == null) break;
                person.gameObject.SetActive(false);
                _dancers.Add(person);
            }
            Avatar.colourBones = true;
            Avatar.bodyColor = Mine;
            Avatar.shirtColor = Mine;
            _floorRingMaterial = Neon.Additive(UI.Look.Orange, 1f, Texture2D.whiteTexture);
            _floorRing = Neon.Shape("Beat Ring", Neon.ThinRing, _floorRingMaterial, transform).transform;
            _floorRing.rotation = Quaternion.Euler(90f, 0f, 0f);
            _floorRing.position = new Vector3(0f, 0.03f, 0f);
        }

        protected override void OnRoundStart()
        {
            foreach (var g in _ghosts) Release(g);
            _ghosts.Clear();
            Judged = Good = 0;
            FitSum = 0f;
            _planned = 0;
            _musicStart = ArcadeSfx.MusicTime;
            float beat = ArcadeSfx.Beat;
            // The first pose lands on a beat a few seconds from now.
            _nextBeat = Mathf.Ceil((float)(_musicStart + 3.5) / beat) * beat - (float)_musicStart;
        }

        protected override void OnAnyFrame(float dt)
        {
            if (Body.Visible) _centre = Mathf.Lerp(_centre, Body.Hips.x, 1f - Mathf.Exp(-dt / 0.8f));
            Avatar.offset = new Vector3(-_centre, 0f, 0f);

            // The stage and the ring on the floor pulse with the music.
            float beat = ArcadeSfx.Beat;
            double music = ArcadeSfx.MusicTime;
            int index = (int)(music / beat);
            if (index != _lastBeat)
            {
                _lastBeat = index;
                Stage.Flash(index % 4 == 0 ? 0.5f : 0.25f);
            }
            float phase = (float)(music / beat - index);
            _floorRing.localScale = Vector3.one * Mathf.Lerp(1.3f, 0.9f, phase);
            Neon.Tint(_floorRingMaterial, UI.Look.Orange, 2.5f * (1f - phase));
        }

        protected override void OnPlay(float dt)
        {
            float now = Now, beat = ArcadeSfx.Beat;
            float progress = Mathf.Clamp01(PlayTime / RoundSeconds);
            while (_nextBeat - now < Lead)
            {
                Spawn(_nextBeat, progress);
                _nextBeat += beat * (progress < 0.4f ? 4f : 2f);
            }

            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                var g = _ghosts[i];
                float left = g.arrive - now;
                float k = Mathf.Clamp01(1f - left / Lead);
                // Eases in, so the figure slows down as it lands.
                float z = Mathf.Lerp(StartZ, 0.05f, 1f - (1f - k) * (1f - k));
                g.root.position = new Vector3(0f, 0f, z);
                if (g.person != null)
                {
                    // A real person beside the player walks the pose in; green or red once judged.
                    g.person.offset = new Vector3(DancerX, 0f, z);
                    g.person.tint = g.judged ? (g.best >= 0.6f ? Right : Wrong) : Color.clear;
                }
                float glow = left > 0f ? Mathf.Lerp(0.9f, 1.5f, k) : Mathf.Max(0f, 1.5f + left * 4f);
                // See-through pink, clearer as it lands; green or red once judged.
                var tint = g.judged ? (g.best >= 0.6f ? Right : Wrong) : Ghostly;
                tint.a = Mathf.Clamp01(glow * 0.45f);
                if (g.material != null) g.material.SetColor("_BaseColor", tint);

                bool near = Mathf.Abs(left) < 0.6f;
                if (!g.judged && Mathf.Abs(left) < 0.3f)
                    g.best = Mathf.Max(g.best, WallShape.Fit(Body, g.target, _centre, near ? ColourBone : null));
                if (!g.judged && left < -0.18f) Judge(g);
                if (left < -0.45f)
                {
                    Release(g);
                    _ghosts.RemoveAt(i);
                }
            }
            bool anyNear = false;
            foreach (var g in _ghosts) anyNear |= Mathf.Abs(g.arrive - now) < 0.6f;
            if (!anyNear) for (int b = 0; b < PlayerAvatar.BoneCount; b++) Avatar.SetBoneColor(b, Mine);
        }

        void ColourBone(int bone, int inside) => Avatar.SetBoneColor(bone, inside == 3 ? Right : inside >= 2 ? Nearly : Wrong, 2.6f);

        void Spawn(float arrive, float progress)
        {
            WallShape move;
            do move = Moves[Random.Range(0, Moves.Length)];
            while (_planned < 3 && (move.leftThigh > 30f || move.rightThigh > 30f || move.name == "ČUČANJ"));
            _planned++;
            var g = new Ghost { arrive = arrive, name = move.name, target = move.Joints() };
            g.root = new GameObject("Pose " + move.name).transform;
            g.root.SetParent(transform, false);
            if (_dancers.Count > 0)
            {
                g.person = _dancers[_dancers.Count - 1];
                _dancers.RemoveAt(_dancers.Count - 1);
                g.person.pose = g.target;
                g.person.offset = new Vector3(DancerX, 0f, StartZ);
                g.person.gameObject.SetActive(true);
                _ghosts.Add(g);
                return;
            }
            g.material = Outdoor.Paint(Ghostly, 0.4f);
            g.material = new Material(g.material);
            foreach (var (a, b, radius) in WallShape.Parts)
            {
                Vector3 p = WallShape.End(g.target, a), q = WallShape.End(g.target, b);
                if (a == b)
                {
                    var head = Neon.Shape("Head", Neon.Sphere, g.material, g.root).transform;
                    head.localPosition = p;
                    head.localScale = Vector3.one * radius * 1.6f;
                    continue;
                }
                var tube = Neon.Shape("Part", Neon.Cylinder, g.material, g.root).transform;
                Vector3 d = q - p;
                tube.localPosition = (p + q) * 0.5f;
                tube.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                tube.localScale = new Vector3(radius * 1.1f, d.magnitude * 0.5f, radius * 1.1f);
            }
            _ghosts.Add(g);
        }

        void Judge(Ghost g)
        {
            g.judged = true;
            Pose.PoseRecorder.Action(g.best >= 0.5f ? "pose-fit" : "pose-miss");
            Judged++;
            FitSum += g.best;
            int points;
            string text;
            Color color;
            if (g.best >= 0.8f) { points = 100; text = "SAVRŠENO"; color = Right; }
            else if (g.best >= 0.62f) { points = 60; text = "DOBRO"; color = Nearly; }
            else if (g.best >= 0.45f) { points = 20; text = "SKORO"; color = UI.Look.Orange; }
            else { points = 0; text = "PROMAŠAJ"; color = Wrong; }
            Vector3 at = new Vector3(0f, 1.95f, 0.2f);
            if (points >= 60)
            {
                Good++;
                AddCombo();
                int multiplier = 1 + Mathf.Min(Combo / 4, 3);
                AddScore(points * multiplier, at, color, multiplier > 1 ? $"{text} x{multiplier}" : $"{text} +{points}");
                Burst(at + Vector3.down * 0.8f, color, 40, 3f);
                ArcadeSfx.Play(g.best >= 0.8f ? ArcadeSfx.Combo : ArcadeSfx.Pop, 0.6f);
            }
            else
            {
                BreakCombo();
                if (points > 0) AddScore(points, at, color, $"{text} +{points}");
                else Popup(text, at, color, 64);
                if (points == 0) ArcadeSfx.Play(ArcadeSfx.Bad, 0.4f);
            }
            FileLog.Write($"[Rhythm] {g.name}: fit {g.best:0.00}");
        }

        protected override void OnRoundEnd()
        {
            foreach (var g in _ghosts) Release(g);
            _ghosts.Clear();
            for (int b = 0; b < PlayerAvatar.BoneCount; b++) Avatar.SetBoneColor(b, Mine);
        }

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => null;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            var simulator = simulators[0];
            float now = Now;
            Ghost next = null;
            foreach (var g in _ghosts)
                if (!g.judged && (next == null || g.arrive < next.arrive)) next = g;
            if (next != null && next.arrive - now < 0.5f) WallShape.Simulate(simulator, next.target);
        }

        public bool TestPassed(out string summary)
        {
            summary = $"poses {Judged}, good {Good}, average fit {(Judged > 0 ? FitSum / Judged : 0f):0.00}, best combo {BestCombo}";
            return Judged >= 6 && Good >= Judged * 0.6f;
        }
    }
}
