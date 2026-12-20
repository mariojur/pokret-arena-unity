using System.Collections.Generic;
using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Ples: dancers showing poses glide towards the players and land on the beat of the music. The players take
    /// each pose as it lands. Closer is more points; a run of good poses multiplies. For two it is a dance battle:
    /// both dance the same poses, judged each on their own, and later in the song some poses are a SOLO for one
    /// player, worth double.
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
            public float arrive;
            public readonly float[] best = new float[2];
            public bool judged;
            /// <summary>-1 for both players; 0 or 1 for a solo.</summary>
            public int solo = -1;
        }

        protected override string Title => "PLESNI DVOBOJ";
        protected override bool TwoPlayers => true;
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
            "Plesači dolaze u ritmu glazbe.\nKad plesač stigne do tebe, budi u istoj pozi! Što točnije, to više bodova.\nU dvoje: dvoboj, a SOLO poza vrijedi duplo.";
        protected override Color Accent => UI.Look.Berry;
        protected override Color[] HandColors => new[] { Mine, Mine };
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Garden);

        static readonly Color Mine = new Color(0.25f, 0.7f, 1f), Ghostly = new Color(1f, 0.45f, 0.75f),
            Right = new Color(0.25f, 0.8f, 0.35f), Nearly = new Color(1f, 0.78f, 0.15f), Wrong = new Color(0.95f, 0.3f, 0.3f);

        readonly List<Ghost> _ghosts = new List<Ghost>();
        /// <summary>Real people who show the coming poses, beside the player (built into the scene by the editor).</summary>
        readonly List<PoseCharacter> _dancers = new List<PoseCharacter>();
        float DancerX => PlayerCount > 1 ? 0f : 1.25f;
        const float PairX = 1.1f;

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
        readonly float[] _centres = new float[2];
        int _soloTurn;
        public readonly int[] GoodBy = new int[2];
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
            foreach (var avatar in new[] { Avatar, Avatar2 })
            {
                if (avatar == null) continue;
                avatar.colourBones = true;
                avatar.bodyColor = Mine;
            }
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
            GoodBy[0] = GoodBy[1] = 0;
            FitSum = 0f;
            _planned = 0;
            _soloTurn = 0;
            _musicStart = ArcadeSfx.MusicTime;
            float beat = ArcadeSfx.Beat;
            // The first pose lands on a beat a few seconds from now.
            _nextBeat = Mathf.Ceil((float)(_musicStart + 3.5) / beat) * beat - (float)_musicStart;
        }

        protected override void OnAnyFrame(float dt)
        {
            bool two = PlayerCount > 1;
            for (int p = 0; p < (two ? 2 : 1); p++)
            {
                var body = BodyOf(p);
                if (body == null || AvatarOf(p) == null) continue;
                if (body.Visible) _centres[p] = Mathf.Lerp(_centres[p], body.Hips.x, 1f - Mathf.Exp(-dt / 0.8f));
                // Alone in the middle; for two side by side with the dancer between them.
                AvatarOf(p).offset = new Vector3((two ? (p == 0 ? -PairX : PairX) : 0f) - _centres[p], 0f, 0f);
            }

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
            float progress = Mathf.Clamp01(PlayTime / RoundLength);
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
                g.root.gameObject.SetActive(PlayerCount < 2 || g.person == null);
                if (g.person != null)
                {
                    // A real person beside the player walks the pose in; green or red once judged.
                    g.person.offset = new Vector3(DancerX, 0f, z);
                    g.person.tint = g.judged ? (BestOf(g) >= 0.6f ? Right : Wrong) : g.solo >= 0 ? UI.PlayersView.Colors[g.solo] * 0.6f : Color.clear;
                }
                float glow = left > 0f ? Mathf.Lerp(0.9f, 1.5f, k) : Mathf.Max(0f, 1.5f + left * 4f);
                // See-through pink, clearer as it lands; green or red once judged.
                var tint = g.judged ? (BestOf(g) >= 0.6f ? Right : Wrong) : Ghostly;
                tint.a = Mathf.Clamp01(glow * 0.45f);
                if (g.material != null) g.material.SetColor("_BaseColor", tint);

                bool near = Mathf.Abs(left) < 0.6f;
                if (!g.judged && Mathf.Abs(left) < 0.3f)
                    for (int p = 0; p < PlayerCount; p++)
                    {
                        if (g.solo >= 0 && g.solo != p) continue;
                        int player = p;
                        g.best[p] = Mathf.Max(g.best[p], WallShape.Fit(BodyOf(p), g.target, _centres[p], near ? (bone, inside) => ColourBone(player, bone, inside) : null));
                    }
                if (!g.judged && left < -0.18f) Judge(g);
                if (left < -0.45f)
                {
                    Release(g);
                    _ghosts.RemoveAt(i);
                }
            }
            bool anyNear = false;
            foreach (var g in _ghosts) anyNear |= Mathf.Abs(g.arrive - now) < 0.6f;
            if (!anyNear) ResetBones();
        }

        float BestOf(Ghost g) => PlayerCount > 1 ? Mathf.Max(g.best[0], g.best[1]) : g.best[0];

        void ResetBones()
        {
            for (int p = 0; p < PlayerCount; p++)
                if (AvatarOf(p) != null)
                    for (int b = 0; b < PlayerAvatar.BoneCount; b++) AvatarOf(p).SetBoneColor(b, Mine);
        }

        void ColourBone(int player, int bone, int inside) => AvatarOf(player).SetBoneColor(bone, inside == 3 ? Right : inside >= 2 ? Nearly : Wrong, 2.6f);

        void Spawn(float arrive, float progress)
        {
            WallShape move;
            do move = Moves[Random.Range(0, Moves.Length)];
            while (_planned < 3 && (move.leftThigh > 30f || move.rightThigh > 30f || move.name == "ČUČANJ"));
            _planned++;
            var g = new Ghost { arrive = arrive, name = move.name, target = move.Joints() };
            // The battle: later in the song every third pose is a solo, the players taking turns.
            if (PlayerCount > 1 && progress > 0.3f && _planned % 3 == 0)
            {
                g.solo = _soloTurn;
                _soloTurn = 1 - _soloTurn;
            }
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
            for (int p = 0; p < PlayerCount; p++)
                if (g.solo < 0 || g.solo == p) Judge(g, p);
            FileLog.Write($"[Rhythm] {g.name}{(g.solo >= 0 ? $" solo P{g.solo + 1}" : "")}: fit {g.best[0]:0.00}{(PlayerCount > 1 ? $" / {g.best[1]:0.00}" : "")}");
        }

        void Judge(Ghost g, int p)
        {
            float best = g.best[p];
            Pose.PoseRecorder.Action(best >= 0.5f ? "pose-fit" : "pose-miss");
            if (p == 0)
            {
                Judged++;
                FitSum += best;
            }
            int points;
            string text;
            Color color;
            if (best >= 0.8f) { points = 100; text = "SAVRŠENO"; color = Right; }
            else if (best >= 0.62f) { points = 60; text = "DOBRO"; color = Nearly; }
            else if (best >= 0.45f) { points = 20; text = "SKORO"; color = UI.Look.Orange; }
            else { points = 0; text = "PROMAŠAJ"; color = Wrong; }
            bool two = PlayerCount > 1;
            if (g.solo >= 0) { points *= 2; text = "SOLO " + text; }
            Vector3 at = new Vector3(two ? (p == 0 ? -PairX : PairX) : 0f, 1.95f, 0.2f);
            if (points >= 60)
            {
                if (p == 0) Good++;
                GoodBy[p]++;
                AddCombo(p);
                int multiplier = 1 + Mathf.Min(ComboOf(p) / 4, 3);
                AddScore(p, points * multiplier, at, color, multiplier > 1 ? $"{text} x{multiplier}" : $"{text} +{points}");
                Burst(at + Vector3.down * 0.8f, two ? UI.PlayersView.Colors[p] : color, 40, 3f);
                ArcadeSfx.Play(best >= 0.8f ? ArcadeSfx.Combo : ArcadeSfx.Pop, 0.6f);
            }
            else
            {
                BreakCombo(p);
                if (points > 0) AddScore(p, points, at, color, $"{text} +{points}");
                else Popup(text, at, color, 64);
                if (points == 0) ArcadeSfx.Play(ArcadeSfx.Bad, 0.4f);
            }
        }

        protected override void OnRoundEnd()
        {
            foreach (var g in _ghosts) Release(g);
            _ghosts.Clear();
            ResetBones();
        }

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => null;
        public float BotLift() => 0f;

        public void Drive(PoseSimulator[] simulators)
        {
            float now = Now;
            Ghost next = null;
            foreach (var g in _ghosts)
                if (!g.judged && (next == null || g.arrive < next.arrive)) next = g;
            if (next == null || next.arrive - now >= 0.5f) return;
            for (int p = 0; p < simulators.Length; p++) WallShape.Simulate(simulators[p], next.target);
        }

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}: poses {Judged}, good {GoodBy[0]}/{GoodBy[1]}, average fit {(Judged > 0 ? FitSum / Judged : 0f):0.00}, best combo {BestCombo}";
            bool ok = Judged >= 6 && Good >= Judged * 0.6f;
            if (PlayerCount > 1) ok &= GoodBy[1] >= Judged * 0.5f;
            return ok;
        }
    }
}
