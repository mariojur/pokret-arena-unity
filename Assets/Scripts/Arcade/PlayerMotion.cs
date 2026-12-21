using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>What a player can be seen doing.</summary>
    public enum MoveKind { Punch, Swing, Throw, Jump, Squat, StepLeft, StepRight, Reach }

    /// <summary>One recognised move. Directions and places are in the player's space: +x their right, +y up, +z towards the camera (into the game).</summary>
    public struct Move
    {
        public int id;
        public MoveKind kind;
        /// <summary>0 left, 1 right; -1 for moves of the whole body.</summary>
        public int side;
        public PunchKind punch;
        public Vector3 from, at, direction;
        /// <summary>The fastest so far, metres per second.</summary>
        public float speed;
        public float time;
    }

    /// <summary>
    /// One player's movement, measured from <see cref="BodySpace"/> at every tracking result: speeds, accelerations,
    /// lean, joint angles, and the moves the games ask for. A move is recognised from the way a hand or the body has
    /// travelled (small state machines), never from a single picture, and as soon as the way is clear, not at its end:
    /// that costs one or two tracking results (35-70 ms), and a one-picture glitch does not count.
    /// Each game keeps its own cursor and takes moves with <see cref="Next"/>.
    /// </summary>
    public sealed class PlayerMotion
    {
        /// <summary>A hand faster than this is on its way somewhere; slower than the second it has stopped.</summary>
        const float StrokeStart = 1.0f, StrokeEnd = 0.7f;
        const float SwingWay = 0.22f, SwingSpeed = 1.5f, PunchWay = 0.06f;
        const float StraightSpeed = 0.8f, HookSpeed = 1.6f, UpperSpeed = 1.5f;
        const float JumpRise = 0.08f, SquatDrop = -0.16f, StepSpeed = 0.55f, StepWay = 0.16f;

        sealed class Stroke
        {
            public bool moving, punched, swung;
            public Vector3 way, from;
            public float peak, startedAt, punchedAt = -9f, reachedFor;
            public bool reached;
        }

        readonly BodySpace _body;
        readonly Stroke[] _strokes = { new Stroke(), new Stroke() };
        readonly List<Move> _moves = new List<Move>();
        int _nextId = 1, _stepping;
        bool _jumping, _squatting;
        float _stepFrom;
        Vector3 _lastHips, _lastVelocity;
        readonly Vector3[] _lastHand = new Vector3[2];
        bool _started;

        /// <summary>The body's speed and acceleration over the floor and up.</summary>
        public Vector3 Velocity { get; private set; }
        public Vector3 Acceleration { get; private set; }
        /// <summary>Hand speed with depth: x right, y up, z towards the camera.</summary>
        public Vector3 HandVelocity(int side) => new Vector3(_body.HandSpeed(side).x, _body.HandSpeed(side).y, _body.ForwardSpeed(side));
        public Vector3 HandAcceleration(int side) => _handAcceleration[side];
        readonly Vector3[] _handAcceleration = new Vector3[2];
        /// <summary>Metres the shoulders are to the right of the hips.</summary>
        public float Lean { get; private set; }
        /// <summary>Degrees, 180 for a straight limb.</summary>
        public float Elbow(int side) => Angle(side == 0 ? 11 : 12, side == 0 ? 13 : 14, side == 0 ? 15 : 16);
        public float Knee(int side) => Angle(side == 0 ? 23 : 24, side == 0 ? 25 : 26, side == 0 ? 27 : 28);
        public bool Jumping => _jumping;
        public bool Squatting => _squatting;
        /// <summary>The hand is on its way: a stroke that has not ended.</summary>
        public bool InStroke(int side) => _strokes[side].moving;
        public IReadOnlyList<Move> Recent => _moves;

        public PlayerMotion(BodySpace body) => _body = body;

        float Angle(int a, int b, int c) => Vector3.Angle(_body.Joint(a) - _body.Joint(b), _body.Joint(c) - _body.Joint(b));

        /// <summary>The next move of a kind that this cursor has not seen; start a cursor with <see cref="Now"/>.</summary>
        public bool Next(MoveKind kind, ref int cursor, out Move move)
        {
            foreach (var m in _moves)
                if (m.id >= cursor && m.kind == kind)
                {
                    cursor = m.id + 1;
                    move = m;
                    return true;
                }
            move = default;
            return false;
        }

        /// <summary>A cursor that skips everything up to now.</summary>
        public int Now => _nextId;

        /// <summary>Called by <see cref="BodySpace"/> for every new tracking result.</summary>
        public void Read(float dt)
        {
            Vector3 hips = _body.Hips;
            if (!_started || (hips - _lastHips).sqrMagnitude > 0.5f)
            {
                // Someone new, or found again: nothing has travelled yet.
                _started = true;
                _lastHips = hips;
                _lastVelocity = Velocity = Vector3.zero;
                foreach (var s in _strokes) s.moving = false;
                _stepping = 0;
                return;
            }
            Vector3 velocity = (hips - _lastHips) / dt;
            Velocity = Vector3.Lerp(Velocity, velocity, 0.6f);
            Acceleration = Vector3.Lerp(Acceleration, (Velocity - _lastVelocity) / dt, 0.5f);
            _lastHips = hips;
            _lastVelocity = Velocity;
            Lean = _body.Shoulders.x - hips.x;
            Body(hips);
            for (int side = 0; side < 2; side++) Hand(side, dt);
            _moves.RemoveAll(m => Time.time - m.time > 1.5f);
        }

        void Body(Vector3 hips)
        {
            float rise = _body.Rise;
            if (!_jumping && rise > JumpRise && Velocity.y > 0.3f) { _jumping = true; Add(MoveKind.Jump, -1, hips, hips, Vector3.up, Velocity.y); }
            else if (_jumping && rise < JumpRise * 0.4f) _jumping = false;
            if (!_squatting && rise < SquatDrop) { _squatting = true; Add(MoveKind.Squat, -1, hips, hips, Vector3.down, -Velocity.y); }
            else if (_squatting && rise > SquatDrop * 0.6f) _squatting = false;
            // A step: the hips go one way for a while.
            int way = Velocity.x > StepSpeed ? 1 : Velocity.x < -StepSpeed ? -1 : 0;
            if (way == 0 || (_stepping != 0 && Mathf.Abs(_stepping) == 1 && way != _stepping) || (Mathf.Abs(_stepping) == 2 && way != _stepping / 2)) { _stepping = way; _stepFrom = hips.x; }
            else if (_stepping == 0) { _stepping = way; _stepFrom = hips.x; }
            else if (Mathf.Abs(_stepping) == 1 && Mathf.Abs(hips.x - _stepFrom) > StepWay)
            {
                Add(way > 0 ? MoveKind.StepRight : MoveKind.StepLeft, -1, new Vector3(_stepFrom, hips.y, 0f), hips, Vector3.right * way, Mathf.Abs(Velocity.x));
                _stepping = way * 2;
            }
        }

        void Hand(int side, float dt)
        {
            var s = _strokes[side];
            Vector3 v = HandVelocity(side), h = _body.Hand(side);
            h.z = _body.Forward(side);
            _handAcceleration[side] = Vector3.Lerp(_handAcceleration[side], (v - _lastHand[side]) / dt, 0.5f);
            _lastHand[side] = v;
            float speed = v.magnitude;

            // A hand held out far and still is a reach.
            int shoulder = side == 0 ? BodySpace.LeftShoulder : BodySpace.RightShoulder;
            bool far = (new Vector3(h.x, h.y, h.z) - (Vector3)(Vector2)_body.Joint(shoulder)).magnitude > 0.5f && h.y > _body.Hips.y + 0.15f && speed < 0.6f;
            s.reachedFor = far ? s.reachedFor + dt : 0f;
            if (!far) s.reached = false;
            else if (!s.reached && s.reachedFor > 0.15f) { s.reached = true; Add(MoveKind.Reach, side, h, h, (h - _body.Joint(shoulder)).normalized, speed); }

            if (!s.moving)
            {
                if (speed < StrokeStart) return;
                Begin(s, h, v, dt);
            }
            else if (speed < StrokeEnd) { s.moving = false; return; }
            // Turned back: the take-back is over and the real stroke begins, or a punch returns.
            else if (Vector3.Dot(v, s.way.normalized) < -0.35f * speed) Begin(s, h, v, dt);
            else
            {
                s.way += v * dt;
                s.peak = Mathf.Max(s.peak, speed);
            }
            if (h.y < _body.Hips.y - 0.2f && v.y <= 0f) return;
            Punch(side, s, h, v);
            if (!s.swung && s.peak > SwingSpeed && s.way.magnitude > SwingWay)
            {
                s.swung = true;
                Vector3 direction = s.way.normalized;
                // From above the head downwards or forwards is a throw or a serve.
                bool over = s.from.y > _body.Head.y - 0.02f && (direction.y < -0.2f || direction.z > 0.45f);
                // From low, forwards: rolling a ball.
                bool under = s.from.y < _body.Hips.y + 0.05f && direction.z > 0.5f;
                Add(over || under ? MoveKind.Throw : MoveKind.Swing, side, s.from, h, direction, s.peak);
            }
        }

        static void Begin(Stroke s, Vector3 at, Vector3 v, float dt)
        {
            s.moving = true;
            s.punched = s.swung = false;
            s.way = v * dt;
            s.from = at - s.way;
            s.peak = v.magnitude;
            s.startedAt = Time.time;
        }

        /// <summary>A straight goes to the camera, a hook across, an uppercut up; low and forwards is a body shot.</summary>
        void Punch(int side, Stroke s, Vector3 h, Vector3 v)
        {
            if (s.punched || Time.time - s.punchedAt < 0.22f || s.way.magnitude < PunchWay || h.y < _body.Hips.y + 0.05f) return;
            float shoulders = _body.Shoulders.y, inwards = side == 0 ? v.x : -v.x;
            PunchKind what;
            float fast;
            if (v.y > UpperSpeed && v.y > Mathf.Abs(v.x) && h.z > 0.22f && v.z > 0.15f && h.y < shoulders + 0.12f) { what = PunchKind.Uppercut; fast = v.y; }
            else if (inwards > HookSpeed && h.z > 0.15f && h.y > shoulders - 0.25f) { what = PunchKind.Hook; fast = inwards; }
            else if (v.z > StraightSpeed && h.z > 0.12f) { what = h.y > shoulders - 0.12f ? PunchKind.Straight : PunchKind.Body; fast = v.z * 1.6f; }
            else return;
            s.punched = true;
            s.punchedAt = Time.time;
            Add(MoveKind.Punch, side, s.from, h, s.way.normalized, fast, what);
        }

        void Add(MoveKind kind, int side, Vector3 from, Vector3 at, Vector3 direction, float speed, PunchKind punch = PunchKind.Straight) =>
            _moves.Add(new Move { id = _nextId++, kind = kind, side = side, from = from, at = at, direction = direction, speed = speed, time = Time.time, punch = punch });
    }
}
