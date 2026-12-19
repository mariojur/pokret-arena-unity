using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Tennis: a player across the net sends the ball; the player returns it with a swing of
    /// either hand when it arrives. The direction of the swing aims the return; a ball the robot cannot reach is
    /// a point for the player, a ball the player misses is a point for the robot.
    /// </summary>
    public sealed class TennisGame : ArcadeGame, IBotGame
    {
        const float HitZ = 0.35f, RobotZ = 12f, Gravity = 6f, BallRadius = 0.11f;

        protected override string Title => "TENIS";
        protected override string HowTo =>
            "Suparnica ti šalje lopticu. Kad stigne do tebe, zamahni reketom i odbij je!\nSmjer zamaha određuje kamo ide.\nPošalji je tamo gdje ona ne stigne.";
        protected override Color Accent => UI.Look.Green;
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Hands;
        protected override PlayerAvatar.Gear HandGear => PlayerAvatar.Gear.Racket;
        protected override Color[] HandColors => new[] { UI.Look.Orange, UI.Look.Orange };

        static readonly Color Ball = new Color(0.85f, 1f, 0.2f), Win = new Color(0.25f, 0.8f, 0.35f), Lose = new Color(0.95f, 0.3f, 0.3f);

        enum State { Wait, ToPlayer, ToRobot }

        Transform _ball, _shadow, _marker, _robot, _racket;
        Material _markerMaterial;
        TrailRenderer _trail;
        State _state;
        Vector3 _from, _to, _velocity;
        float _flight, _duration, _wait, _robotX, _missChance;
        int _rally;
        UnityEngine.UI.Text _tally;

        public int PlayerPoints { get; private set; }
        public int RobotPoints { get; private set; }
        public int Returns { get; private set; }
        public int Served { get; private set; }

        protected override void Build()
        {
            Court();
            // A real-looking tennis ball: bright yellow-green felt with a white seam.
            _ball = Outdoor.Solid("Ball", Neon.Sphere, Outdoor.Paint(Ball, 0.1f), transform, Vector3.zero, Vector3.one * BallRadius * 2f, null, false).transform;
            var seam = Outdoor.Solid("Seam", Neon.Ring, Outdoor.Paint(Color.white, 0.2f), _ball, Vector3.zero, Vector3.one * 0.5f, Quaternion.Euler(0f, 90f, 20f), false);
            _trail = _ball.gameObject.AddComponent<TrailRenderer>();
            _trail.time = 0.25f;
            _trail.widthMultiplier = BallRadius * 1.6f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            _trail.sharedMaterial = Neon.Particles(new Color(1f, 1f, 0.75f, 0.5f));
            _trail.sharedMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            _trail.colorGradient = new Gradient { alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) } };
            _shadow = Neon.Shape("Ball Shadow", Neon.Quad, Neon.Fade(new Color(0.1f, 0.15f, 0.1f, 0.35f), Neon.Dot), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _shadow.localScale = Vector3.one * 0.5f;
            _markerMaterial = Neon.Additive(Color.white, 1f, Texture2D.whiteTexture);
            _marker = Neon.Shape("Marker", Neon.ThinRing, _markerMaterial, transform).transform;
            _marker.localScale = Vector3.one * 0.35f;

            // The robot: a friendly white and orange body with a racket.
            _robot = new GameObject("Robot").transform;
            _robot.SetParent(transform, false);
            var body = Outdoor.Paint(new Color(0.95f, 0.95f, 0.97f), 0.6f);
            var torso = Neon.Shape("Body", Neon.Cylinder, body, _robot).transform;
            torso.localPosition = new Vector3(0f, 1.15f, 0f);
            torso.localScale = new Vector3(0.36f, 0.45f, 0.36f);
            var head = Neon.Shape("Head", Neon.Sphere, body, _robot).transform;
            head.localPosition = new Vector3(0f, 1.85f, 0f);
            head.localScale = Vector3.one * 0.34f;
            var eye = Neon.Shape("Eye", Neon.Cube, Neon.Glow(new Color(0.2f, 0.75f, 1f), 3f), _robot).transform;
            eye.localPosition = new Vector3(0f, 1.87f, -0.17f);
            eye.localScale = new Vector3(0.22f, 0.05f, 0.02f);
            var base_ = Neon.Shape("Base", Neon.Cylinder, Outdoor.Paint(UI.Look.Orange, 0.4f), _robot).transform;
            base_.localPosition = new Vector3(0f, 0.05f, 0f);
            base_.localScale = new Vector3(0.7f, 0.05f, 0.7f);
            var band = Outdoor.Solid("Band", Neon.Cylinder, Outdoor.Paint(UI.Look.Orange, 0.4f), _robot, new Vector3(0f, 1.3f, 0f), new Vector3(0.38f, 0.06f, 0.38f), null, false);
            _racket = Neon.Shape("Racket", Neon.Ring, Outdoor.Paint(UI.Look.Coral, 0.4f, true), _robot).transform;
            var strings = Outdoor.Solid("Strings", Neon.Cylinder, Neon.Fade(new Color(1f, 1f, 1f, 0.45f)), _racket, Vector3.zero, new Vector3(1.75f, 0.01f, 1.75f), Quaternion.Euler(90f, 0f, 0f), false);
            Outdoor.Solid("Handle", Neon.Cylinder, Outdoor.Paint(new Color(0.25f, 0.25f, 0.3f), 0.3f), _racket, new Vector3(0f, -1.6f, 0f), new Vector3(0.18f, 0.6f, 0.18f), null, false);
            _racket.localPosition = new Vector3(0.45f, 1.3f, -0.1f);
            _racket.localScale = Vector3.one * 0.28f;
            _robot.position = new Vector3(0f, 0f, RobotZ);
            _robot.localScale = Vector3.one * 1.5f;
            var person = Opponent(1);
            if (person != null)
            {
                // A real player instead of the robot shapes: she faces the player, the racket in her right hand.
                foreach (var part in new[] { torso, head, eye, base_, band.transform }) Destroy(part.gameObject);
                person.transform.SetParent(_robot, false);
                person.transform.localPosition = Vector3.zero;
                person.transform.localScale = Vector3.one / 1.5f;
                person.transform.localRotation = Quaternion.identity;
                PoseCharacter.FaceForward(person);
                person.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * person.transform.localRotation;
                _racket.localPosition = new Vector3(0.36f, 0.78f, -0.12f);
            }

            var tallyBack = UI.Look.HudPill(ScreenRoot, "Tally", 26f);
            UI.UiKit.Place(tallyBack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(340f, 60f));
            _tally = UI.Look.Text(tallyBack.transform, "", 34, Color.white);
            UI.UiKit.Fill(_tally.rectTransform);
            // Higher than in the other games, so the robot and the court show above the player's head.
            PlaceCamera(new Vector3(0f, 1.75f, -1.3f), new Vector3(0f, 1.2f, 8f));
        }

        void Court()
        {
            // A sand court: a smooth clay-coloured floor with white lines, posts and a real net.
            var floor = Outdoor.Solid("Court", Neon.Cube, Outdoor.Paint(new Color(0.85f, 0.55f, 0.38f), 0.1f), transform, new Vector3(0f, 0.005f, 6.5f), new Vector3(6.6f, 0.01f, 16f), null, false);
            var line = Outdoor.Paint(Color.white, 0.3f);
            void Bar(Vector3 position, Vector3 size)
            {
                var bar = Neon.Shape("Line", Neon.Cube, line, transform).transform;
                bar.position = position;
                bar.localScale = size;
            }
            const float half = 2.6f;
            Bar(new Vector3(-half, 0.02f, 6.5f), new Vector3(0.05f, 0.02f, 14f));
            Bar(new Vector3(half, 0.02f, 6.5f), new Vector3(0.05f, 0.02f, 14f));
            Bar(new Vector3(0f, 0.02f, -0.5f), new Vector3(half * 2f, 0.02f, 0.05f));
            Bar(new Vector3(0f, 0.02f, 13.5f), new Vector3(half * 2f, 0.02f, 0.05f));
            Bar(new Vector3(0f, 0.02f, 6.5f), new Vector3(0.04f, 0.02f, 14f));
            // The net: a dark see-through mesh with a white band on top and a post at each end.
            var net = Neon.Shape("Net", Neon.Quad, Neon.Fade(new Color(0.1f, 0.12f, 0.15f, 0.45f), Neon.Grid(30, 6)), transform).transform;
            net.position = new Vector3(0f, 0.45f, 6.5f);
            net.localScale = new Vector3(half * 2f + 0.4f, 0.9f, 1f);
            foreach (float x in new[] { -half - 0.25f, half + 0.25f })
                Outdoor.Solid("Net Post", Neon.Cylinder, Outdoor.Paint(new Color(0.3f, 0.32f, 0.35f), 0.5f), transform, new Vector3(x, 0.5f, 6.5f), new Vector3(0.07f, 0.5f, 0.07f));
            var top = Neon.Shape("Net Top", Neon.Cube, Outdoor.Paint(Color.white, 0.3f), transform).transform;
            top.position = new Vector3(0f, 0.92f, 6.5f);
            top.localScale = new Vector3(half * 2f + 0.4f, 0.05f, 0.05f);
        }

        protected override void OnRoundStart()
        {
            PlayerPoints = RobotPoints = Returns = Served = 0;
            _rally = 0;
            _state = State.Wait;
            _wait = 1.2f;
            _ball.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
            Tally();
        }

        void Tally() => _tally.text = $"TI {PlayerPoints}  :  {RobotPoints} ONA";

        protected override void OnAnyFrame(float dt)
        {
            // The robot follows the ball when it is coming back to it, and drifts to the middle otherwise.
            float goal = _state == State.ToRobot ? _to.x : _state == State.ToPlayer ? _from.x * 0.5f : 0f;
            float speed = 2.4f + Mathf.Clamp01(PlayTime / RoundSeconds) * 1.2f;
            _robotX = Mathf.MoveTowards(_robotX, Mathf.Clamp(goal, -2.4f, 2.4f), speed * dt);
            _robot.position = new Vector3(_robotX, Mathf.Abs(Mathf.Sin(Time.time * 3f)) * 0.05f, RobotZ);
            _racket.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 2f) * 10f);
        }

        protected override void OnPlay(float dt)
        {
            float progress = Mathf.Clamp01(PlayTime / RoundSeconds);
            switch (_state)
            {
                case State.Wait:
                    _wait -= dt;
                    if (_wait <= 0f) Serve(progress);
                    break;
                case State.ToPlayer:
                    Fly(dt);
                    float left = (_ball.position.z - HitZ) / Mathf.Max(-_velocity.z, 0.1f);
                    // The ring shows where the ball will come; it tightens as it arrives.
                    float near = Mathf.Clamp01(1f - left / _duration);
                    _marker.localScale = Vector3.one * Mathf.Lerp(0.7f, 0.3f, near);
                    Neon.Tint(_markerMaterial, Color.white, 0.4f + near * 2f);
                    // A generous moment to hit: from a third of a second before the ball arrives to just after.
                    if (left < 0.32f && left > -0.15f) TryHit();
                    if (_state == State.ToPlayer && left <= -0.15f) PointTo(false);
                    break;
                case State.ToRobot:
                    Fly(dt);
                    if (_ball.position.z >= RobotZ - 0.3f)
                    {
                        bool reached = Mathf.Abs(_robotX - _ball.position.x) < 0.65f && Random.value > _missChance;
                        if (reached)
                        {
                            ArcadeSfx.Play(ArcadeSfx.Pop, 0.6f, 0.8f);
                            _racket.localRotation = Quaternion.Euler(0f, 0f, 60f);
                            SendToPlayer(_ball.position, progress);
                        }
                        else PointTo(true);
                    }
                    break;
            }
        }

        void Serve(float progress)
        {
            Served++;
            _rally = 0;
            _ball.gameObject.SetActive(true);
            _trail.Clear();
            ArcadeSfx.Play(ArcadeSfx.Pop, 0.6f, 0.8f);
            SendToPlayer(new Vector3(_robotX + 0.4f, 1.4f, RobotZ - 0.3f), progress);
        }

        void SendToPlayer(Vector3 from, float progress)
        {
            float centre = Body.Visible ? Body.Shoulders.x : 0f;
            // Within reach of a step and a stretch; further to the side as the game goes on.
            float reach = Mathf.Lerp(0.55f, 1.1f, progress);
            var to = new Vector3(Mathf.Clamp(centre + Random.Range(-reach, reach), -2f, 2f), Random.Range(0.85f, 1.75f), HitZ);
            Launch(from, to, Mathf.Lerp(1.7f, 1.05f, progress) * Random.Range(0.92f, 1.08f));
            _state = State.ToPlayer;
            _marker.position = to;
            _marker.gameObject.SetActive(true);
            _missChance = Mathf.Lerp(0.05f, 0.18f, progress);
        }

        void Launch(Vector3 from, Vector3 to, float duration)
        {
            _from = from;
            _to = to;
            _duration = duration;
            _flight = 0f;
            // Starts so that gravity brings it to the end point in the given time.
            _velocity = (to - from) / duration - 0.5f * Vector3.down * Gravity * duration;
            _ball.position = from;
        }

        void Fly(float dt)
        {
            _flight += dt;
            _velocity += Vector3.down * Gravity * dt;
            _ball.position += _velocity * dt;
            _shadow.position = new Vector3(_ball.position.x, 0.03f, _ball.position.z);
            float height = Mathf.Clamp01(_ball.position.y / 2f);
            _shadow.localScale = Vector3.one * Mathf.Lerp(0.5f, 0.25f, height);
        }

        void TryHit()
        {
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = Body.Hand(side);
                // Measured to where the ball arrives, so swinging a moment early still counts.
                float distance = Vector2.Distance(new Vector2(hand.x, hand.y), new Vector2(_to.x, _to.y));
                Vector3 swing = Body.HandSpeed(side);
                bool fast = swing.magnitude > 1.4f || Body.ForwardSpeed(side) > 0.9f;
                if (distance > 0.45f || !fast) continue;

                Returns++;
                _rally++;
                Pose.PoseRecorder.Action("hit");
                AddCombo();
                // The sideways part of the swing aims the return.
                float aim = Mathf.Clamp(_ball.position.x + swing.x * 0.7f, -2.4f, 2.4f);
                var to = new Vector3(aim, 1.3f, RobotZ - 0.3f);
                Launch(_ball.position, to, Mathf.Lerp(1.25f, 0.95f, Mathf.Clamp01(swing.magnitude / 5f)));
                _state = State.ToRobot;
                _marker.gameObject.SetActive(false);
                int points = 10 + 5 * Mathf.Min(_rally - 1, 6);
                AddScore(points, _ball.position + Vector3.up * 0.3f, UI.Look.Orange, _rally > 2 ? $"IZMJENA {_rally}! +{points}" : null);
                ArcadeSfx.Play(ArcadeSfx.Hit, 0.9f, 1.25f);
                Burst(_ball.position, Ball, 20, 3f, 0.06f);
                Shake(0.04f);
                return;
            }
        }

        void PointTo(bool player)
        {
            _state = State.Wait;
            _wait = 1.3f;
            _marker.gameObject.SetActive(false);
            Burst(_ball.position, player ? Win : Lose, 30, 3f, 0.07f);
            _ball.gameObject.SetActive(false);
            if (player)
            {
                PlayerPoints++;
                AddScore(50, new Vector3(0f, 2f, 3f), Win, "POEN! +50");
                ArcadeSfx.Play(ArcadeSfx.Combo, 0.7f);
                Stage.Flash(1f);
            }
            else
            {
                RobotPoints++;
                BreakCombo();
                Popup("ONA DOBIVA POEN", new Vector3(0f, 1.9f, 1f), Lose, 56, 1.1f);
                ArcadeSfx.Play(ArcadeSfx.Bad, 0.5f);
            }
            Tally();
        }

        protected override void OnRoundEnd()
        {
            _ball.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
        }

        protected override string ResultText(bool record, int best) =>
            $"{FinalScore}|Poeni {PlayerPoints} : {RobotPoints}" + (record ? "  ·  NOVI REKORD!" : $"  ·  Rekord: {best}");

        // The simulated player for the editor test: meets the ball with a sideways swing.
        public Vector3? BotHand(int side)
        {
            if (_state != State.ToPlayer) return null;
            if ((_to.x > Body.Shoulders.x) != (side == 1)) return null;
            float left = (_ball.position.z - HitZ) / Mathf.Max(-_velocity.z, 0.1f);
            float swing = side == 1 ? -1f : 1f;
            // Waits beside the ball's end point, then swings through it.
            if (left > 0.3f) return _to + new Vector3(-swing * 0.45f, 0f, 0f);
            return _to + new Vector3(swing * 0.5f, 0f, 0f);
        }

        public float? BotStep() => _state == State.ToPlayer ? _to.x : (float?)null;
        public float BotLift() => 0f;

        public bool TestPassed(out string summary)
        {
            summary = $"returns {Returns} of {Served} serves plus rallies, points {PlayerPoints} : {RobotPoints}";
            return Returns >= 6 && Returns >= RobotPoints * 2;
        }
    }
}
