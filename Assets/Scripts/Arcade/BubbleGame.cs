using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Mjehurići: rainbow soap bubbles float up around the player on the beach, and the player pops them by
    /// touching them with a moving hand. Small bubbles give more points; a golden star bubble doubles the points
    /// for a few seconds. Pops close together make a combo. Nothing bad happens: a game for the whole family.
    /// </summary>
    public sealed class BubbleGame : ArcadeGame, IBotGame
    {
        const float Plane = 0.3f, PopSpeed = 0.35f, TopY = 2.6f, DoubleSeconds = 6f;

        sealed class Bubble
        {
            public Transform transform;
            public Vector3 position;
            public float radius, rise, phase, age;
            public bool alive, star;
        }

        protected override string Title => "MJEHURIĆI";
        protected override string HowTo =>
            "Mjehurići od sapunice lete prema nebu.\nPucaj ih rukama – dodirni ih pokretom ruke!\nMali mjehurići nose više bodova, zlatna zvijezda duplo.";
        protected override Color Accent => UI.Look.Violet;
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;
        protected override Color[] HandColors => new[] { new Color(0.6f, 0.45f, 1f), new Color(0.6f, 0.45f, 1f) };

        readonly List<Bubble> _bubbles = new List<Bubble>();
        Material _soap, _star, _shine;
        float _nextSpawn, _doubleUntil;

        public int Popped { get; private set; }
        public int Spawned { get; private set; }
        public int Escaped { get; private set; }

        protected override void Build()
        {
            Avatar.shirtColor = new Color(0.6f, 0.45f, 1f);
            // Through the player's eyes: the hands low in front, the bubbles rising past them.
            PlaceCamera(new Vector3(0f, 1.7f, -1.1f), new Vector3(0f, 1.4f, 3f));
            _soap = Outdoor.Glass(Color.white, 0.32f, 0.95f);
            _soap.SetTexture("_BaseMap", SoapFilm());

            _star = Outdoor.Glass(new Color(1f, 0.85f, 0.3f), 0.55f, 0.95f);

            _shine = Neon.Fade(new Color(1f, 1f, 1f, 0.85f), Neon.Dot);
        }

        protected override void OnRoundStart()
        {
            foreach (var b in _bubbles) b.transform.gameObject.SetActive(false);
            foreach (var b in _bubbles) b.alive = false;
            Popped = Spawned = Escaped = 0;
            _nextSpawn = 0.4f;
            _doubleUntil = 0f;
        }

        protected override void OnPlay(float dt)
        {
            float progress = Mathf.Clamp01(PlayTime / RoundSeconds);
            if (PlayTime >= _nextSpawn)
            {
                Spawn(progress);
                // More and more bubbles: from about two a second to four.
                _nextSpawn = PlayTime + Mathf.Lerp(0.55f, 0.26f, progress) * Random.Range(0.7f, 1.3f) / Prefs.Pace;
            }

            foreach (var b in _bubbles)
            {
                if (!b.alive) continue;
                b.age += dt;
                b.position.y += b.rise * dt;
                // A gentle sideways wobble, as soap bubbles drift in the air.
                float sway = Mathf.Sin(b.age * 1.6f + b.phase) * 0.18f * dt;
                b.position.x += sway;
                b.transform.position = b.position;
                float breathe = 1f + Mathf.Sin(b.age * 5f + b.phase) * 0.03f;
                b.transform.localScale = new Vector3(breathe, 2f - breathe, breathe) * b.radius * 2f;
                b.transform.Rotate(0f, dt * 40f, 0f, Space.World);
                if (TryPop(b)) continue;
                if (b.position.y > TopY)
                {
                    b.alive = false;
                    b.transform.gameObject.SetActive(false);
                    Escaped++;
                    Sparks.Burst(b.position, new Color(0.85f, 0.95f, 1f), 6, 0.8f, 0.04f);
                }
            }
        }

        void Spawn(float progress)
        {
            float centre = Body.Visible ? Mathf.Clamp(Body.Shoulders.x, -1.2f, 1.2f) : 0f;
            bool star = PlayTime > 8f && Random.value < 0.06f;
            var b = Take();
            b.alive = true;
            b.star = star;
            b.age = 0f;
            b.phase = Random.Range(0f, 6.3f);
            b.radius = star ? 0.16f : Random.Range(0.1f, 0.22f);
            // Smaller bubbles rise faster: they are harder to catch.
            b.rise = Mathf.Lerp(0.75f, 0.42f, Mathf.InverseLerp(0.1f, 0.22f, b.radius)) * Mathf.Lerp(1f, 1.35f, progress) * Prefs.Pace;
            b.position = new Vector3(centre + Random.Range(-1.15f, 1.15f), Random.Range(0.25f, 0.55f), Plane + Random.Range(-0.05f, 0.05f));
            var renderer = b.transform.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = star ? _star : _soap;
            b.transform.GetChild(1).gameObject.SetActive(star);
            b.transform.position = b.position;
            b.transform.localScale = Vector3.one * b.radius * 2f;
            b.transform.gameObject.SetActive(true);
            Spawned++;
        }

        Bubble Take()
        {
            foreach (var b in _bubbles)
                if (!b.alive) return b;
            var go = Neon.Shape("Bubble", Neon.Sphere, _soap, transform);
            // A soft white window reflection at the top left, which makes it read as a bubble.
            var shine = Neon.Shape("Shine", Neon.Quad, _shine, go.transform).transform;
            shine.localPosition = new Vector3(-0.2f, 0.22f, -0.42f);
            shine.localScale = Vector3.one * 0.28f;
            var star = Neon.Shape("Star", Neon.Quad, Neon.Fade(new Color(1f, 0.95f, 0.6f, 0.95f), StarTexture()), go.transform).transform;
            star.localScale = Vector3.one * 0.7f;
            star.gameObject.AddComponent<FaceCamera>();
            var bubble = new Bubble { transform = go.transform };
            _bubbles.Add(bubble);
            return bubble;
        }

        bool TryPop(Bubble b)
        {
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = Body.Hand(side);
                float distance = Vector2.Distance(new Vector2(hand.x, hand.y), new Vector2(b.position.x, b.position.y));
                if (distance > b.radius + 0.12f) continue;
                // A hand held still does not pop them: the player has to reach.
                if (Body.HandSpeed(side).magnitude < PopSpeed) continue;
                Pop(b);
                return true;
            }
            return false;
        }

        void Pop(Bubble b)
        {
            Pose.PoseRecorder.Action("pop");
                        b.alive = false;
            b.transform.gameObject.SetActive(false);
            Popped++;
            AddCombo();
            bool doubled = PlayTime < _doubleUntil;
            int points = Mathf.RoundToInt(Mathf.Lerp(20f, 10f, Mathf.InverseLerp(0.1f, 0.22f, b.radius)));
            points += Mathf.Min(Combo, 10);
            if (doubled) points *= 2;
            Color color = Color.HSVToRGB(Mathf.Repeat(b.phase / 6.3f, 1f), 0.55f, 1f);
            if (b.star)
            {
                _doubleUntil = PlayTime + DoubleSeconds;
                points += 30;
                ShowBanner("DUPLI BODOVI!", UI.Look.Orange, 1.2f);
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.7f);
                color = UI.Look.Yellow;
            }
            AddScore(points, b.position + Vector3.up * 0.2f, doubled ? UI.Look.Orange : color, doubled ? $"x2 +{points}" : null);
            ArcadeSfx.Play(ArcadeSfx.Pop, 0.8f, Random.Range(1.1f, 1.5f) + (0.22f - b.radius) * 2f);
            // Droplets fly out in a ring, in the colours of the soap film.
            Sparks.Burst(b.position, color, b.star ? 30 : 14, 1.8f, 0.05f);
            Sparks.Burst(b.position, new Color(0.9f, 0.97f, 1f), 8, 1.2f, 0.035f);
            if (Combo > 0 && Combo % 10 == 0)
            {
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.5f);
            }
        }

        protected override void OnRoundEnd()
        {
            foreach (var b in _bubbles)
            {
                b.alive = false;
                b.transform.gameObject.SetActive(false);
            }
        }

        // ---------- Textures ----------

        static Texture2D _film, _starTexture;

        /// <summary>Soap film: soft bands of rainbow colour that swirl over the bubble.</summary>
        static Texture2D SoapFilm()
        {
            if (_film != null) return _film;
            const int size = 128;
            _film = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float swirl = v * 2.2f + Mathf.Sin(u * Mathf.PI * 4f + v * 5f) * 0.18f + Mathf.PerlinNoise(u * 5f, v * 5f) * 0.4f;
                    var c = Color.HSVToRGB(Mathf.Repeat(swirl, 1f), 0.45f, 1f);
                    pixels[y * size + x] = c;
                }
            _film.SetPixels32(pixels);
            _film.Apply(true);
            _film.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _film;
        }

        static Texture2D StarTexture()
        {
            if (_starTexture != null) return _starTexture;
            const int size = 64;
            _starTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    float angle = Mathf.Atan2(p.y, p.x) + Mathf.PI / 2f;
                    float r = Mathf.Lerp(0.22f, 0.5f, Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 2.5f)), 2f));
                    float a = Mathf.Clamp01((r - p.magnitude) * 30f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            _starTexture.SetPixels32(pixels);
            _starTexture.Apply();
            _starTexture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _starTexture;
        }

        // ---------- The simulated player ----------

        public Vector3? BotHand(int side)
        {
            Bubble best = null;
            float bestScore = float.MaxValue;
            float shoulder = Body.Shoulders.x;
            foreach (var b in _bubbles)
            {
                if (!b.alive || b.position.y < 0.7f || b.position.y > 2.2f) continue;
                if ((b.position.x > shoulder) != (side == 1)) continue;
                float score = Mathf.Abs(b.position.x - shoulder) + (2.2f - b.position.y) * 0.3f;
                if (score < bestScore) { bestScore = score; best = b; }
            }
            if (best == null) return null;
            // Reaches a little past the bubble, so the hand is moving when it gets there.
            return best.position + new Vector3(0f, best.rise * 0.25f, 0f);
        }

        public float? BotStep() => null;
        public float BotLift() => 0f;

        public bool TestPassed(out string summary)
        {
            summary = $"popped {Popped} of {Spawned}, escaped {Escaped}, best combo {BestCombo}";
            return Popped > 10 && Popped >= Spawned / 3;
        }
    }
}
