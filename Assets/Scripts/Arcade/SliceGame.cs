using System.Collections.Generic;
using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Voćni rez: fruit is thrown up in a sunny garden, and the player cuts it with quick hand swipes.
    /// Spiky cactus balls must not be touched. Cuts close together make a combo; three in one swipe is a bonus.
    /// Seen through the player's eyes: only the hands are drawn. One or two players: with two, both cut the same fruit
    /// side by side, each with their own hands (blue and coral bands) and points; the most points wins.
    /// </summary>
    public sealed class SliceGame : ArcadeGame, IBotGame, IMultiBot
    {
        /// <summary>A hand must move at least this fast, in metres per second, to cut.</summary>
        public const float CutSpeed = 1.15f;
        const float Gravity = 5.2f, Plane = 0.3f;

        sealed class Flyer
        {
            public Transform transform;
            public Fruit.Kind kind;
            public Vector3 position, velocity, spin;
            public float radius, age;
            public int colour;
            public bool mine, golden, alive;
            // A big fruit needs two cuts; a fast one flies at 1.5 times the speed.
            public bool big;
            public int hitsLeft = 1;
            public float pace = 1f, lastHit = -9f;
        }

        /// <summary>The kinds of wave, so the game keeps changing.</summary>
        enum Pattern { Mixed, Row, Fast, Big, CactusRow, Centre }
        const float FrenzySeconds = 8f, StealHalf = 0.32f;

        sealed class Piece
        {
            public Transform transform;
            public Vector3 velocity, spin;
            public float age;
        }

        sealed class Wave
        {
            public Transform transform;
            public Material material;
            public Color color;
            public float age;
        }

        protected override bool ScoreRival => true;
        protected override string Title => "VOĆNI REZ";
        protected override string HowTo =>
            "Brzim zamahom ruke sijeci voće koje leti.\nNE DIRAJ bodljikave kaktuse! Veliku lubenicu presijeci dvaput.\nNiz rezova podiže množitelj, a kraj je ZAVRŠNICA.\nDvoje: svatko reže na svojoj strani, sredina je za oboje.";
        protected override bool TwoPlayers => true;
        protected override Color Accent => UI.Look.Coral;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Garden);
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;
        protected override Color[] HandColors => new[] { new Color(0.55f, 0.85f, 1f), new Color(0.55f, 0.85f, 1f) };

        static readonly Fruit.Kind[] Everyday = { Fruit.Kind.Watermelon, Fruit.Kind.Apple, Fruit.Kind.Lemon, Fruit.Kind.Kiwi, Fruit.Kind.Pomegranate, Fruit.Kind.Pear, Fruit.Kind.Lime };

        readonly List<Flyer> _flyers = new List<Flyer>();
        readonly List<Piece> _pieces = new List<Piece>();
        readonly List<Wave> _waves = new List<Wave>();
        // Per player and hand: [player * 2 + side].
        readonly Vector3[] _lastHand = new Vector3[4];
        readonly float[] _lastCutTime = { -9f, -9f, -9f, -9f };
        readonly int[] _cutsThisSwipe = new int[4];
        readonly float[] _lastCut = { -9f, -9f };
        readonly int[] _lastBodyFrame = { -1, -1 };
        readonly int[] _cutsBy = new int[2];
        float _nextWave, _roundLength = 60f;
        bool _frenzy;
        int _multiplier = 1, _waveCount, _steals, _bigSplit;
        Transform _stealZone;

        public int Cuts { get; private set; }
        public int CutsBy(int player) => _cutsBy[player];
        public int MinesHit { get; private set; }
        public int Missed { get; private set; }
        public int Launched { get; private set; }

        protected override void Build()
        {
            // Through the player's eyes, a little above and behind their head.
            PlaceCamera(new Vector3(0f, 1.7f, -1.1f), new Vector3(0f, 1.5f, 3f));
            // With two players, the middle strip belongs to both: a soft golden glass band.
            _stealZone = new GameObject("Steal Zone").transform;
            _stealZone.SetParent(transform, false);
            Outdoor.Solid("Band", Neon.Cube, Outdoor.Glass(new Color(1f, 0.85f, 0.3f), 0.12f), _stealZone, new Vector3(0f, 1.2f, Plane + 0.6f), new Vector3(StealHalf * 2f, 2.8f, 0.02f), null, false);
            _stealZone.gameObject.SetActive(false);
        }

        protected override void OnPlayersChosen()
        {
            if (_stealZone != null) _stealZone.gameObject.SetActive(PlayerCount > 1);
        }

        protected override void OnRoundStart()
        {
            foreach (var f in _flyers) Kill(f);
            Cuts = MinesHit = Missed = Launched = 0;
            _cutsBy[0] = _cutsBy[1] = 0;
            _nextWave = 0.6f;
            _roundLength = TimeLeft;
            _frenzy = false;
            _multiplier = 1;
            _waveCount = _steals = _bigSplit = 0;
            ArcadeSfx.Crowd(0.12f);
        }

        protected override void OnPlay(float dt)
        {
            float progress = Mathf.Clamp01(PlayTime / Mathf.Max(1f, _roundLength - FrenzySeconds));
            if (!_frenzy && TimeLeft <= FrenzySeconds && _roundLength > FrenzySeconds * 2f)
            {
                // The finale: a shower of fruit, no cacti, double points.
                _frenzy = true;
                ShowBanner("ZAVRŠNICA! x2", UI.Look.Yellow, 1.4f);
                ArcadeSfx.Play(ArcadeSfx.Sting, 0.7f);
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.6f);
                ArcadeSfx.Crowd(0.3f);
                FileLog.Write("[Slice] Finale");
                _nextWave = 0.2f;
            }
            _nextWave -= dt;
            if (_nextWave <= 0f)
            {
                LaunchWave(progress);
                _nextWave = _frenzy ? Random.Range(0.4f, 0.55f) : Mathf.Lerp(1.5f, 0.75f, progress) * Random.Range(0.8f, 1.2f);
            }

            foreach (var f in _flyers)
            {
                if (!f.alive) continue;
                float step = dt * f.pace;
                f.age += step;
                f.velocity += Vector3.down * Gravity * step;
                f.position += f.velocity * step;
                f.transform.position = f.position;
                f.transform.Rotate(f.spin * dt, Space.World);
                if (f.position.y < -0.6f && f.velocity.y < 0f)
                {
                    if (!f.mine)
                    {
                        Missed++;
                        BreakCombo(0);
                        BreakCombo(1);
                    }
                    Kill(f);
                }
            }
            CheckHands();
        }

        protected override void OnAnyFrame(float dt)
        {
            for (int i = _pieces.Count - 1; i >= 0; i--)
            {
                var p = _pieces[i];
                p.age += dt;
                p.velocity += Vector3.down * Gravity * dt;
                p.transform.position += p.velocity * dt;
                p.transform.Rotate(p.spin * dt, Space.World);
                p.transform.localScale *= Mathf.Exp(-dt * 1.6f);
                if (p.age > 0.9f)
                {
                    Destroy(p.transform.gameObject);
                    _pieces.RemoveAt(i);
                }
            }
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                var w = _waves[i];
                w.age += dt;
                float t = w.age / 0.35f;
                w.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 0.9f, t);
                Neon.Tint(w.material, w.color, 3f * (1f - t));
                if (t >= 1f)
                {
                    Destroy(w.transform.gameObject);
                    Destroy(w.material);
                    _waves.RemoveAt(i);
                }
            }
        }

        protected override void OnRoundEnd()
        {
            foreach (var f in _flyers)
                if (f.alive)
                {
                    Burst(f.position, Fruit.Of(f.kind).juice, 10, 2f);
                    Kill(f);
                }
            ArcadeSfx.Crowd(0.08f);
            FileLog.Write($"[Slice] Round: waves {_waveCount}, cuts {Cuts} ({_cutsBy[0]}/{_cutsBy[1]}), big fruit split {_bigSplit}, steals {_steals}, cacti hit {MinesHit}, fell {Missed}");
        }

        void LaunchWave(float progress)
        {
            _waveCount++;
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.25f, Random.Range(0.9f, 1.2f));
            bool two = PlayerCount > 1;
            if (_frenzy)
            {
                int many = two ? 5 : Random.Range(3, 5);
                for (int i = 0; i < many; i++) Shot(Random.value < 0.15f ? Kind.Golden : Kind.Fruit, i * 0.08f, null, 1f);
                return;
            }
            // Early on, plain waves; then every kind of wave, picked at random.
            var pattern = PlayTime < 5f ? Pattern.Mixed : (Pattern)Random.Range(0, two ? 6 : 5);
            switch (pattern)
            {
                case Pattern.Row:
                    // A line of fruit across the screen, one after another: one long swipe takes them all.
                    int length = Random.Range(4, 6);
                    float from = Random.value < 0.5f ? -1.2f : 1.2f;
                    for (int i = 0; i < length; i++) Shot(Kind.Fruit, i * 0.22f, Mathf.Lerp(from, -from, i / (length - 1f)), 1f);
                    break;
                case Pattern.Fast:
                    Popup("BRZO!", new Vector3(0f, 1.9f, Plane), UI.Look.Orange, 56, 0.7f);
                    for (int i = 0; i < (two ? 4 : 2); i++) Shot(Kind.Fruit, i * 0.15f, null, 1.5f);
                    break;
                case Pattern.Big:
                    Shot(Kind.Big, 0f, two ? -0.8f : (float?)null, 0.85f);
                    if (two) Shot(Kind.Big, 0f, 0.8f, 0.85f);
                    Shot(Kind.Fruit, 0.3f, null, 1f);
                    break;
                case Pattern.CactusRow:
                    // Fruit with cacti in between: cut carefully.
                    for (int i = 0; i < 5; i++) Shot(i % 2 == 1 ? Kind.Cactus : Kind.Fruit, i * 0.2f, Mathf.Lerp(-1.2f, 1.2f, i / 4f), 1f);
                    break;
                case Pattern.Centre:
                    // A golden fruit in the middle, for whoever gets there first.
                    Shot(Kind.Golden, 0f, 0f, 1f);
                    Shot(Kind.Fruit, 0.2f, null, 1f);
                    break;
                default:
                    int count = 1 + Random.Range(0, 1 + Mathf.RoundToInt(progress * 3f)) + (two ? 1 : 0);
                    for (int i = 0; i < count; i++)
                    {
                        float roll = Random.value;
                        bool mine = roll < Mathf.Lerp(0.07f, 0.2f, progress) && PlayTime > 4f;
                        Shot(mine ? Kind.Cactus : roll > 0.96f ? Kind.Golden : Kind.Fruit, i * 0.2f, null, 1f);
                    }
                    break;
            }
        }

        enum Kind { Fruit, Golden, Cactus, Big }

        /// <summary>
        /// Throws one thing. With two players the fruit is fair: each thing thrown on one side is thrown again
        /// mirrored on the other side, and the middle strip is for both.
        /// </summary>
        void Shot(Kind kind, float delay, float? apexX, float pace)
        {
            bool two = PlayerCount > 1;
            float apex = apexX ?? (two ? Random.Range(0.5f, 1.25f) * (Random.value < 0.5f ? -1f : 1f) : Random.Range(-1.25f, 1.25f));
            Launch(kind, delay, apex, pace);
            if (two && Mathf.Abs(apex) > StealHalf && apexX == null) Launch(kind, delay, -apex, pace);
        }

        void Launch(Kind what, float delay, float apexX, float pace)
        {
            bool mine = what == Kind.Cactus, golden = what == Kind.Golden;
            var kind = mine ? Fruit.Kind.Cactus : golden ? Fruit.Kind.Golden : what == Kind.Big ? Fruit.Kind.Watermelon : Everyday[Random.Range(0, Everyday.Length)];
            var f = Take(kind);
            Launched++;
            f.mine = mine;
            f.golden = golden;
            f.big = what == Kind.Big;
            f.hitsLeft = f.big ? 2 : 1;
            f.pace = pace;
            f.lastHit = -9f;
            f.transform.localScale = Vector3.one * (f.big ? 1.8f : 1f);
            f.radius = Fruit.Of(kind).radius * (f.big ? 1.8f : 1f);
            float startX = Mathf.Clamp(apexX + Random.Range(-0.7f, 0.7f), -1.9f, 1.9f);
            float apexY = Random.Range(1.5f, 2.1f), startY = -0.2f - delay * 2f;
            float up = Mathf.Sqrt(2f * Gravity * (apexY - startY));
            float rise = up / Gravity;
            f.position = new Vector3(startX, startY, Plane);
            f.velocity = new Vector3((apexX - startX) / rise, up, 0f);
            f.spin = Random.onUnitSphere * Random.Range(90f, 260f);
            f.age = 0f;
            f.alive = true;

            f.transform.position = f.position;
            f.transform.gameObject.SetActive(true);
        }

        Flyer Take(Fruit.Kind kind)
        {
            foreach (var f in _flyers)
                if (!f.alive && f.kind == kind) return f;
            var flyer = new Flyer { transform = Fruit.Make(kind, transform), kind = kind };
            _flyers.Add(flyer);
            return flyer;
        }

        void Kill(Flyer f)
        {
            f.alive = false;
            f.transform.gameObject.SetActive(false);
        }

        void CheckHands()
        {
            for (int player = 0; player < PlayerCount; player++) CheckHands(player, BodyOf(player));
        }

        void CheckHands(int player, BodySpace body)
        {
            bool newResult = body.Frame != _lastBodyFrame[player];
            for (int side = 0; side < 2; side++)
            {
                int k = player * 2 + side;
                Vector3 now = body.Hand(side);
                if (!body.Visible)
                {
                    _lastHand[k] = now;
                    continue;
                }
                Vector3 from = _lastHand[k];
                _lastHand[k] = now;
                if (!newResult) continue;
                float speed = body.HandSpeed(side).magnitude;
                if (Time.time - _lastCutTime[k] > 0.3f) _cutsThisSwipe[k] = 0;

                foreach (var f in _flyers)
                {
                    if (!f.alive) continue;
                    float distance = DistanceToSegment(new Vector2(f.position.x, f.position.y), new Vector2(from.x, from.y), new Vector2(now.x, now.y));
                    if (f.mine)
                    {
                        // Only a moving hand hits a cactus: one thrown at a hand held still is not the player's fault.
                        if (distance < f.radius + 0.06f && speed > 0.6f) HitMine(f, player);
                        continue;
                    }
                    if (speed < CutSpeed || distance >= f.radius + 0.12f) continue;
                    // Two players: each cuts on their own side (player 1 on the left); the middle strip is for both.
                    if (PlayerCount > 1 && Mathf.Abs(f.position.x) > StealHalf && (f.position.x < 0f) != (player == 0)) continue;
                    if (f.big && f.hitsLeft > 1)
                    {
                        if (Time.time - f.lastHit < 0.25f) continue;
                        Crack(f, player);
                        continue;
                    }
                    Cut(f, player, side, now - from);
                }
            }
            _lastBodyFrame[player] = body.Frame;
        }

        void Cut(Flyer f, int player, int side, Vector3 swipe)
        {
            Pose.PoseRecorder.Action(player == 0 ? "cut" : "cut2");
            Cuts++;
            _cutsBy[player]++;
            if (Time.time - _lastCut[player] < 0.8f) AddCombo(player);
            else
            {
                BreakCombo(player);
                AddCombo(player);
            }
            int k = player * 2 + side;
            _lastCut[player] = Time.time;
            _lastCutTime[k] = Time.time;
            _cutsThisSwipe[k]++;

            // The multiplier grows with the combo: x2 from 5 cuts in a row, x3 from 10, x4 from 15; the finale doubles it.
            int multiplier = 1 + Mathf.Min(3, ComboOf(player) / 5);
            if (player == 0 && multiplier != _multiplier)
            {
                if (multiplier > _multiplier)
                {
                    Popup($"MNOŽITELJ x{multiplier}!", f.position + Vector3.up * 0.5f, UI.Look.Yellow, 64, 0.9f);
                    ArcadeSfx.Play(ArcadeSfx.Sting, 0.4f);
                }
                _multiplier = multiplier;
            }
            if (_frenzy) multiplier *= 2;
            Color color = Fruit.Of(f.kind).juice;
            int points = (f.golden ? 50 : f.big ? 30 : 10) * multiplier;
            bool steal = PlayerCount > 1 && Mathf.Abs(f.position.x) <= StealHalf;
            if (steal)
            {
                points += 10;
                _steals++;
            }
            // With two players the points show in the player's colour, so each sees whose they are.
            AddScore(player, points, f.position, PlayerCount > 1 ? UI.PlayersView.Colors[player] : color,
                steal ? $"SREDINA! +{points}" : f.big ? $"PREPOLOVLJENA! +{points}" : multiplier > 1 ? $"+{points} x{multiplier}" : null);
            if (f.big)
            {
                _bigSplit++;
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.4f);
            }
            if (_cutsThisSwipe[k] == 3)
            {
                AddScore(player, 30, f.position + Vector3.up * 0.3f, UI.Look.Yellow, "TROSTRUKI REZ! +30");
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.7f);
                Stage.Flash(1f);
            }
            else if (Combo > 0 && Combo % 5 == 0)
            {
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.6f);
            }

            ArcadeSfx.Play(ArcadeSfx.Slice, 0.8f, 1f + Mathf.Min(ComboOf(player), 8) * 0.04f);
            // Juice splashes out.
            Burst(f.position, color, f.golden ? 50 : 34, 3.2f, 0.07f);
            Shockwave(f.position, Color.white);

            // Two halves fly apart across the swipe.
            Vector3 across = Vector3.Cross(swipe.sqrMagnitude > 1e-6f ? swipe.normalized : Vector3.right, Vector3.forward);
            for (int half = -1; half <= 1; half += 2)
            {
                // The flat cut side faces the other half.
                var piece = Fruit.Half(f.kind, transform).transform;
                if (f.big) piece.localScale *= 1.8f;
                piece.position = f.position + across * half * 0.06f;
                piece.rotation = Quaternion.FromToRotation(Vector3.down, -across * half) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                _pieces.Add(new Piece
                {
                    transform = piece,
                    velocity = f.velocity * 0.4f + across * half * 1.6f + swipe.normalized * 1.2f,
                    spin = Random.onUnitSphere * 400f,
                });
            }
            Kill(f);
        }

        /// <summary>The first cut of a big fruit: it cracks, spins and jumps a little; one more cut splits it.</summary>
        void Crack(Flyer f, int player)
        {
            f.hitsLeft--;
            f.lastHit = Time.time;
            f.velocity = new Vector3(f.velocity.x * 0.5f, Mathf.Max(f.velocity.y, 1.6f), 0f);
            f.spin *= 2.5f;
            f.transform.localScale = Vector3.one * 1.65f;
            AddScore(player, 5, f.position, PlayerCount > 1 ? UI.PlayersView.Colors[player] : UI.Look.Orange, "JOŠ JEDNOM!");
            Burst(f.position, Fruit.Of(f.kind).juice, 16, 2.4f, 0.06f);
            ArcadeSfx.Play(ArcadeSfx.Thud, 0.6f, 1.4f);
        }

        void HitMine(Flyer f, int player)
        {
            MinesHit++;
            BreakCombo(player);
            AddScore(player, -30, f.position, UI.Look.Coral, PlayerCount > 1 ? $"{NameOf(player)}: KAKTUS! -30" : "KAKTUS! -30");
            ArcadeSfx.Play(ArcadeSfx.Bad, 0.8f);
            ArcadeSfx.Play(ArcadeSfx.Thud, 0.9f);
            Burst(f.position, new Color(0.35f, 0.7f, 0.3f), 50, 4f, 0.1f);
            Shockwave(f.position, UI.Look.Coral);
            FlashScreen(UI.Look.Coral, 0.4f);
            Shake(0.12f);
            Kill(f);
        }

        void Shockwave(Vector3 position, Color color)
        {
            var material = Neon.Additive(color, 3f, Texture2D.whiteTexture);
            var ring = Neon.Shape("Wave", Neon.ThinRing, material, transform).transform;
            ring.position = position;
            ring.rotation = Quaternion.identity;
            _waves.Add(new Wave { transform = ring, material = material, color = color });
        }

        static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(point, a + ab * t);
        }

        /// <summary>For the editor test and a demo: where a good player's hands would go now.</summary>
        public Vector3? BotTarget(int side) => BotTarget(Body, side, 0f, null);

        /// <summary>A good cut for one hand of <paramref name="body"/>, taking fruit on its own side of <paramref name="middle"/>.</summary>
        Vector3? BotTarget(BodySpace body, int side, float middle, BodySpace other)
        {
            Flyer best = null;
            float bestScore = float.MaxValue;
            Vector3 hand = body.Hand(side);
            float centre = other == null ? middle : body.Shoulders.x;
            foreach (var f in _flyers)
            {
                if (!f.alive || f.mine || f.position.y < 1.3f) continue; // cut where the player sees it
                // With two, each takes the fruit nearer to them.
                if (other != null && Mathf.Abs(f.position.x - body.Shoulders.x) > Mathf.Abs(f.position.x - other.Shoulders.x)) continue;
                // Each hand takes its own half (of the screen, or of the player's own share).
                if ((side == 1) != (f.position.x > centre)) continue;
                float d = Vector3.Distance(f.position, hand);
                if (d < bestScore)
                {
                    bestScore = d;
                    best = f;
                }
            }
            if (best == null) return null;
            // Aim beyond the crystal, so the hand passes through it fast.
            Vector3 through = best.position + (best.position - hand).normalized * 0.5f;
            return through;
        }

        public Vector3? BotHand(int side) => BotTarget(side);

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length; p++)
            {
                var body = PlayerCount > 1 ? BodyOf(p) : p == 0 ? Body : null;
                if (body == null) continue;
                var other = PlayerCount > 1 ? BodyOf(1 - p) : null;
                float home = p == 0 ? -0.8f : 0.8f;
                BotDriver.Drive(simulators[p], side => BotTarget(body, side, 0f, other), null, 0f, null, home);
            }
        }
        public float? BotStep() => null;
        public float BotLift() => 0f;

        public bool TestPassed(out string summary)
        {
            summary = $"players {PlayerCount}, cuts {Cuts} ({_cutsBy[0]}/{_cutsBy[1]}), mines hit {MinesHit}, fell {Missed}, launched {Launched}, best combo {BestCombo}, scores {ScoreOf(0)}/{ScoreOf(1)}, waves {_waveCount}, big split {_bigSplit}, steals {_steals}, finale {_frenzy}";
            return Cuts >= Launched / 3 && Cuts > 5 && _frenzy && (PlayerCount < 2 || (_cutsBy[0] > 2 && _cutsBy[1] > 2));
        }

        public IEnumerable<Vector3> Mines()
        {
            foreach (var f in _flyers)
                if (f.alive && f.mine) yield return f.position;
        }
    }
}
