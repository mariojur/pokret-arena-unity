using UnityEngine;
using UnityEngine.UI;
using PokretArena.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Odbojka: beach volleyball against a team of two see-through players. The ball comes over the net, and the
    /// player hits it back with raised hands when it arrives above them; the side of the hit and the swing send
    /// it left or right. A ball the other team cannot reach is a point; a ball the player misses is theirs.
    /// </summary>
    public sealed class VolleyGame : ArcadeGame, IBotGame
    {
        const float HitZ = 0.3f, NetZ = 4.2f, FarZ = 8.5f, HalfWidth = 2.8f, Reach = 0.5f, BallRadius = 0.13f;

        enum Flight { Wait, ToPlayer, ToThem, Down }

        protected override string Title => "ODBOJKA";
        protected override string HowTo =>
            "Lopta leti preko mreže prema tebi.\nKad stigne iznad tebe, udari je podignutim rukama!\nŠalji je tamo gdje protivnici ne stignu.";
        protected override Color Accent => Look.TealBright;
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;
        protected override Color[] HandColors => new[] { new Color(1f, 0.8f, 0.55f), new Color(1f, 0.8f, 0.55f) };

        Transform _ball, _shadow, _marker;
        Material _markerMaterial;
        readonly Runner[] _them = new Runner[2];
        readonly float[] _theirX = { -1.3f, 1.3f };
        Flight _flight;
        Vector3 _from, _to;
        float _time, _duration, _height, _wait;
        int _rally, _catcher;
        Text _tally;

        public int Hits { get; private set; }
        public int Served { get; private set; }
        public int Ours { get; private set; }
        public int Theirs { get; private set; }

        protected override void Build()
        {
            Avatar.shirtColor = Look.TealBright;
            Court();
            _ball = Outdoor.Solid("Ball", Neon.Sphere, Outdoor.Painted(Panels(), Color.white, 0.35f), transform, Vector3.zero, Vector3.one * BallRadius * 2f, null, true).transform;
            _shadow = Neon.Shape("Ball Shadow", Neon.Quad, Neon.Fade(new Color(0.15f, 0.12f, 0.05f, 0.35f), Neon.Dot), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _markerMaterial = Neon.Additive(Color.white, 1f, Texture2D.whiteTexture);
            _marker = Neon.Shape("Marker", Neon.ThinRing, _markerMaterial, transform).transform;
            _marker.localScale = Vector3.one * 0.4f;

            var skin = Outdoor.Glass(new Color(1f, 0.6f, 0.5f), 0.5f, 0.5f);
            var shirt = Outdoor.Glass(new Color(1f, 0.35f, 0.3f), 0.6f, 0.5f);
            for (int i = 0; i < 2; i++)
            {
                _them[i] = Runner.Wrap(i == 0 ? "Left Opponent" : "Right Opponent", transform, Opponent(i + 1), skin, shirt);
                _them[i].transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }

            var back = Look.HudPill(ScreenRoot, "Tally", 26f);
            UiKit.Place(back.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(360f, 64f));
            _tally = Look.Text(back.transform, "", 38, Color.white);
            UiKit.Fill(_tally.rectTransform);
            PlaceCamera(new Vector3(0f, 1.7f, -1.3f), new Vector3(0f, 1.8f, 6f));
        }

        void Court()
        {
            // Blue tape lines on the sand, a net on two posts with a white band on top.
            var tape = Outdoor.Paint(new Color(0.2f, 0.5f, 0.95f), 0.3f);
            void Line(Vector3 at, Vector3 size) => Outdoor.Solid("Line", Neon.Cube, tape, transform, at, size, null, false);
            float back = -1.6f, far = NetZ + (NetZ - back);
            Line(new Vector3(-HalfWidth, 0.01f, (back + far) * 0.5f), new Vector3(0.06f, 0.01f, far - back));
            Line(new Vector3(HalfWidth, 0.01f, (back + far) * 0.5f), new Vector3(0.06f, 0.01f, far - back));
            Line(new Vector3(0f, 0.01f, back), new Vector3(HalfWidth * 2f, 0.01f, 0.06f));
            Line(new Vector3(0f, 0.01f, far), new Vector3(HalfWidth * 2f, 0.01f, 0.06f));
            var pole = Outdoor.Paint(new Color(0.95f, 0.95f, 0.95f), 0.5f);
            foreach (float x in new[] { -HalfWidth - 0.4f, HalfWidth + 0.4f })
                Outdoor.Solid("Net Post", Neon.Cylinder, pole, transform, new Vector3(x, 1.25f, NetZ), new Vector3(0.09f, 1.25f, 0.09f));
            var net = Neon.Shape("Net", Neon.Quad, Neon.Fade(new Color(0.12f, 0.12f, 0.15f, 0.55f), Neon.Grid(40, 8)), transform).transform;
            net.position = new Vector3(0f, 1.95f, NetZ);
            net.localScale = new Vector3(HalfWidth * 2f + 0.8f, 0.9f, 1f);
            Outdoor.Solid("Net Band", Neon.Cube, Outdoor.Paint(Color.white, 0.3f), transform, new Vector3(0f, 2.42f, NetZ), new Vector3(HalfWidth * 2f + 0.8f, 0.07f, 0.03f), null, false);
        }

        protected override void OnRoundStart()
        {
            Hits = Served = Ours = Theirs = 0;
            _rally = 0;
            Serve(1.2f);
            Tally();
        }

        void Serve(float delay)
        {
            _flight = Flight.Wait;
            _wait = delay;
            _ball.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
            _shadow.gameObject.SetActive(false);
        }

        /// <summary>The ball goes to a spot above the player, reachable with raised hands.</summary>
        void ToPlayer(Vector3 from)
        {
            float centre = Body.Visible ? Mathf.Clamp(Body.Shoulders.x, -2f, 2f) : 0f;
            float head = Body.Visible ? Body.Shoulders.y : 1.45f;
            _from = from;
            _to = new Vector3(Mathf.Clamp(centre + Random.Range(-0.7f, 0.7f), -2.3f, 2.3f), head + Random.Range(0.4f, 0.65f), HitZ);
            _duration = Random.Range(1.45f, 1.75f) / Prefs.Pace;
            _height = 2.2f;
            _time = 0f;
            _flight = Flight.ToPlayer;
            _ball.gameObject.SetActive(true);
            _marker.gameObject.SetActive(true);
            _shadow.gameObject.SetActive(true);
            _marker.position = _to;
        }

        protected override void OnAnyFrame(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                // The other team moves towards where the ball will come down.
                float target = (i == 0 ? -1.3f : 1.3f);
                if (_flight == Flight.ToThem && i == _catcher) target = _to.x;
                float before = _theirX[i];
                _theirX[i] = Mathf.MoveTowards(_theirX[i], target, dt * 2.6f);
                _them[i].transform.position = new Vector3(_theirX[i], 0f, FarZ - 1.5f);
                float moving = Mathf.Abs(_theirX[i] - before) / Mathf.Max(dt, 0.001f);
                if (_flight == Flight.ToThem && i == _catcher && _time > _duration - 0.35f) _them[i].Pose(0f, 0f, 160f);
                else _them[i].Run(moving * 1.5f, dt);
            }
        }

        protected override void OnPlay(float dt)
        {
            switch (_flight)
            {
                case Flight.Wait:
                    _wait -= dt;
                    if (_wait <= 0f)
                    {
                        Served++;
                        ToPlayer(new Vector3(Random.Range(-1.5f, 1.5f), 2.4f, FarZ - 1f));
                        ArcadeSfx.Play(ArcadeSfx.Hit, 0.6f, 0.8f);
                    }
                    return;
                case Flight.ToPlayer:
                    Move(dt);
                    float left = _duration - _time;
                    Neon.Tint(_markerMaterial, Color.white, 0.4f + Mathf.Clamp01(1f - left) * 2f);
                    if (left < 0.32f && left > -0.25f && TryHit()) return;
                    if (left <= -0.25f) Drop(false);
                    return;
                case Flight.ToThem:
                    Move(dt);
                    if (_time >= _duration)
                    {
                        // Does the other team get to it?
                        float gap = Mathf.Abs(_theirX[_catcher] - _to.x);
                        bool reached = gap < 0.65f && Random.value > Mathf.Min(0.12f + _rally * 0.05f, 0.4f) * (1f / Prefs.Pace);
                        if (reached)
                        {
                            _rally++;
                            ArcadeSfx.Play(ArcadeSfx.Hit, 0.6f, 0.85f);
                            ToPlayer(_ball.position);
                        }
                        else Drop(true);
                    }
                    return;
                case Flight.Down:
                    _time += dt;
                    _ball.position += Vector3.down * dt * 3f;
                    if (_ball.position.y < BallRadius) _ball.position = new Vector3(_ball.position.x, BallRadius, _ball.position.z);
                    if (_time > 0.8f) Serve(0.6f);
                    return;
            }
        }

        void Move(float dt)
        {
            _time += dt;
            float k = _time / _duration;
            var p = Vector3.LerpUnclamped(_from, _to, k);
            p.y += 4f * _height * k * (1f - k);
            _ball.position = p;
            _ball.Rotate(dt * 300f, dt * 120f, 0f, Space.Self);
            _shadow.position = new Vector3(p.x, 0.02f, p.z);
            _shadow.localScale = Vector3.one * Mathf.Lerp(0.5f, 0.2f, Mathf.Clamp01(p.y / 4f));
        }

        bool TryHit()
        {
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = Body.Hand(side);
                // Raised: the hand is above the shoulders.
                if (hand.y < Body.Shoulders.y + 0.05f) continue;
                float distance = Vector2.Distance(new Vector2(hand.x, hand.y), new Vector2(_ball.position.x, _ball.position.y));
                if (distance > Reach) continue;
                Hits++;
                Pose.PoseRecorder.Action("hit");
                AddCombo();
                int points = 10 + 2 * Mathf.Min(Combo, 10);
                AddScore(points, _ball.position + Vector3.up * 0.3f, Look.Yellow, _rally > 1 ? $"IZMJENA {_rally}! +{points}" : null);
                ArcadeSfx.Play(ArcadeSfx.Hit, 0.9f, Random.Range(1f, 1.15f));
                Sparks.Burst(_ball.position, Color.white, 16, 2.4f, 0.05f);
                // Where it goes: the side of the ball the hand hit, and the hand's sideways swing.
                float aim = (_ball.position.x - hand.x) * 2.5f + Body.HandSpeed(side).x * 0.5f + Random.Range(-0.8f, 0.8f);
                float target = Mathf.Clamp(_ball.position.x * 0.5f + aim, -HalfWidth + 0.3f, HalfWidth - 0.3f);
                _from = _ball.position;
                _to = new Vector3(target, 0.9f, FarZ - 1.2f);
                _duration = 1.25f;
                _height = 1.6f;
                _time = 0f;
                _flight = Flight.ToThem;
                _catcher = Mathf.Abs(_theirX[0] - target) < Mathf.Abs(_theirX[1] - target) ? 0 : 1;
                _marker.gameObject.SetActive(false);
                return true;
            }
            return false;
        }

        void Drop(bool ours)
        {
            _flight = Flight.Down;
            _time = 0f;
            _marker.gameObject.SetActive(false);
            Sparks.Burst(new Vector3(_ball.position.x, 0.1f, _ball.position.z), new Color(0.95f, 0.85f, 0.6f), 30, 2f, 0.06f);
            if (ours)
            {
                Ours++;
                AddScore(50, new Vector3(_ball.position.x, 2f, _ball.position.z), Look.Green, "POEN! +50");
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.7f);
            }
            else
            {
                Theirs++;
                BreakCombo();
                Popup("POEN ZA NJIH", new Vector3(0f, 2f, 1f), Look.Coral, 56, 1.1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.5f);
            }
            _rally = 0;
            Tally();
        }

        void Tally() => _tally.text = $"TI {Ours}  -  {Theirs} ONI";

        protected override string ResultText(bool record, int best) => null;

        static Texture2D _panels;

        /// <summary>A volleyball: white, yellow and blue curved panels.</summary>
        static Texture2D Panels()
        {
            if (_panels != null) return _panels;
            const int size = 128;
            _panels = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var colors = new[] { new Color(1f, 1f, 1f), new Color(1f, 0.82f, 0.2f), new Color(0.2f, 0.45f, 0.9f) };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float band = u * 3f + Mathf.Sin(v * Mathf.PI * 2f) * 0.35f;
                    int i = Mathf.FloorToInt(Mathf.Repeat(band, 3f));
                    float edge = Mathf.Abs(Mathf.Repeat(band, 1f) - 0.5f);
                    pixels[y * size + x] = edge > 0.46f ? new Color(0.35f, 0.35f, 0.4f) : colors[i];
                }
            _panels.SetPixels32(pixels);
            _panels.Apply(true);
            _panels.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _panels;
        }

        // ---------- The simulated player ----------

        public Vector3? BotHand(int side)
        {
            if (_flight != Flight.ToPlayer) return null;
            float left = _duration - _time;
            if (left > 0.7f) return null;
            // Both hands up under the arriving ball, the right one a little to the side.
            return _to + new Vector3(side == 0 ? -0.12f : 0.12f, -0.1f, 0f);
        }

        public float? BotStep()
        {
            if (_flight != Flight.ToPlayer) return null;
            return _to.x;
        }

        public float BotLift() => 0f;

        public bool TestPassed(out string summary)
        {
            summary = $"hits {Hits} of {Served} serves plus returns, points {Ours} : {Theirs}";
            return Hits >= 5 && Ours + Theirs > 0 && Hits >= Theirs * 2;
        }
    }
}
