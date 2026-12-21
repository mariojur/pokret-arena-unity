using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// One side of the tennis court. Each athlete has their own space: the origin in the middle of their baseline,
    /// +x to their right, +z towards the net and the other side; <see cref="World"/> turns it into the game world.
    /// </summary>
    public abstract class TennisAthlete
    {
        public const float NetZ = 11.885f, Length = 23.77f, HalfWidth = 4.115f, ServiceZ = 6.4f;

        public readonly int index;
        public string name = "";
        /// <summary>Where they stand, and how fast they move.</summary>
        public Vector3 at = new Vector3(0f, 0f, -0.6f), velocity;
        public PoseCharacter person;
        /// <summary>The hand that holds the racket: 0 left, 1 right.</summary>
        public int racketHand = 1;
        // The match.
        public int points, games;
        public int winners, aces, faults, errors, returns, fastest;

        protected TennisAthlete(int index) => this.index = index;

        public Vector3 World(Vector3 local) => index == 0 ? local : new Vector3(-local.x, local.y, Length - local.z);
        public Vector3 Local(Vector3 world) => index == 0 ? world : new Vector3(-world.x, world.y, Length - world.z);
        public float Yaw => index == 0 ? 0f : 180f;

        public void NewMatch() => points = games = winners = aces = faults = errors = returns = fastest = 0;
    }

    /// <summary>
    /// A person playing: their steps to the side become a run across the court, their swing is the racket's swing.
    /// The run forwards and back to the ball is done for them. The home spot is learned again between the points,
    /// so nobody has to come back to one exact place in the room.
    /// </summary>
    public sealed class HumanTennis : TennisAthlete
    {
        public const float TopSpeed = 7.5f;
        public readonly BodySpace body;
        public float gain = 4.5f, startX, home;
        /// <summary>How late a swing is seen after it is made; learned from the player's own hits.</summary>
        public float delay = 0.12f;
        public int seen;
        int _otherHand;
        bool _placed;

        public HumanTennis(int index, BodySpace body) : base(index) => this.body = body;

        /// <param name="ready">Between points: standing still here becomes the middle again.</param>
        /// <param name="ball">Where the ball will be met, if it is coming.</param>
        public void Move(bool ready, Vector3? ball, float dt)
        {
            if (!body.Visible) { velocity = Vector3.zero; return; }
            if (!_placed) { home = body.Hips.x; _placed = true; }
            if (ready) home = Mathf.Lerp(home, body.Hips.x, 1f - Mathf.Exp(-dt / 0.5f));
            float x = Mathf.Clamp(startX + (body.Hips.x - home) * gain, -6f, 6f), z = -0.6f;
            if (ball.HasValue)
            {
                Vector3 b = ball.Value;
                z = Mathf.Clamp(b.z - 0.45f, -3.5f, NetZ - 1.2f);
                // The last half metre is given: beside the ball, not on top of it.
                float side = b.x >= x ? -1f : 1f, wanted = b.x + side * 0.65f;
                if (Mathf.Abs(wanted - x) < 0.9f) x = Mathf.MoveTowards(x, wanted, 0.5f);
            }
            Vector3 target = new Vector3(x, 0f, z);
            Vector3 next = Vector3.MoveTowards(at, Vector3.Lerp(at, target, 1f - Mathf.Exp(-dt / 0.09f)), TopSpeed * dt);
            velocity = Vector3.Lerp(velocity, (next - at) / Mathf.Max(dt, 0.001f), 1f - Mathf.Exp(-dt / 0.08f));
            at = next;
        }

        /// <summary>The racket goes to the hand that swings: two swings of the other hand in a row change it.</summary>
        public bool Swung(int side)
        {
            _otherHand = side == racketHand ? 0 : _otherHand + 1;
            if (_otherHand < 2) return false;
            racketHand = side;
            _otherHand = 0;
            return true;
        }
    }

    /// <summary>
    /// The computer's tennis player. It has to run to every ball with a limited speed and a reaction time, so a ball
    /// far from it is a winner; it aims away from the player, and misses more when it is stretched or the ball is fast.
    /// </summary>
    public sealed class TennisBrain : TennisAthlete
    {
        public readonly float skill;
        public readonly Puppet puppet = new Puppet();
        float _seenAt, _hitAt = -9f, _noise;
        Vector3 _contact, _hitBall;
        bool _coming, _backhand, _party;
        Vector3 _left = new Vector3(-0.12f, 1.1f, 0.35f), _right = new Vector3(0.2f, 1.05f, 0.35f);
        float _serveAt = -9f;

        public float Speed => Mathf.Lerp(3.9f, 6.9f, skill);
        public float Reaction => Mathf.Lerp(0.42f, 0.14f, skill);

        public TennisBrain(int index, float skill) : base(index) => this.skill = skill;

        /// <summary>The ball has been hit towards this side: it will be met here.</summary>
        public void Watch(Vector3 contact)
        {
            _coming = true;
            _contact = contact;
            _seenAt = Time.time;
            _noise = Random.Range(-1f, 1f) * Mathf.Lerp(0.35f, 0.08f, skill);
            _backhand = contact.x < at.x - 0.1f;
        }

        public void Ignore() => _coming = false;
        public void Celebrate(bool on) => _party = on;
        public void ServeToss() => _serveAt = Time.time;
        public void Hit(Vector3 ball) { _hitAt = Time.time; _hitBall = ball; _coming = false; }

        /// <summary>Metres from the racket's comfortable reach to the ball; 0 when it is reached.</summary>
        public float Short(Vector3 ball) => Mathf.Max(0f, Mathf.Abs(ball.x - at.x) - 1.25f) + Mathf.Max(0f, Mathf.Abs(ball.z - at.z) - 1.1f) + Mathf.Max(0f, ball.y - 2.7f);

        public void Move(float restX, float restZ, float contactIn, float dt)
        {
            Vector3 target = new Vector3(restX, 0f, restZ);
            float speed = Speed * 0.75f;
            if (_coming && Time.time - _seenAt > Reaction)
            {
                target = new Vector3(_contact.x + (_backhand ? 0.65f : -0.65f) + _noise, 0f, Mathf.Clamp(_contact.z - 0.45f, -4f, NetZ - 1.2f));
                speed = Speed;
            }
            // Starts and stops like a runner, not at once.
            Vector3 want = Vector3.ClampMagnitude((target - at) / 0.16f, speed);
            velocity = Vector3.MoveTowards(velocity, want, dt * Mathf.Lerp(16f, 26f, skill));
            at += velocity * dt;
            Pose(contactIn, dt);
        }

        void Pose(float contactIn, float dt)
        {
            Vector3 left = new Vector3(-0.1f, 1.08f, 0.38f), right = new Vector3(0.16f, 1.02f, 0.36f);
            float dip = 0.07f, bend = 0.12f, lean = 0f, twist = 0f, follow = 0.09f;
            float since = Time.time - _hitAt, serving = Time.time - _serveAt;
            float side = _backhand ? -1f : 1f;
            if (_party)
            {
                left = new Vector3(-0.3f, 1.95f, 0.05f);
                right = new Vector3(0.3f, 2f + Mathf.Sin(Time.time * 7f) * 0.06f, 0.05f);
                dip = 0.02f;
            }
            else if (serving < 1.4f && serving >= 0f)
            {
                // The serve: the left hand sends the ball up, the racket goes behind the head and over it.
                float up = Mathf.Clamp01(serving / 0.45f);
                left = Vector3.Lerp(new Vector3(-0.1f, 1f, 0.35f), new Vector3(-0.12f, 2.05f, 0.25f), Mathf.Sin(up * Mathf.PI * 0.5f));
                right = serving < 0.68f ? new Vector3(0.38f, 1.62f, -0.22f) : serving < 0.86f ? new Vector3(0.12f, 2.12f, 0.2f) : new Vector3(-0.25f, 0.95f, 0.45f);
                if (serving > 0.7f) left = new Vector3(-0.2f, 1.1f, 0.2f);
                twist = serving < 0.68f ? 40f : -25f;
                follow = 0.045f;
            }
            else if (since < 0.45f)
            {
                // Through the ball and over to the other shoulder.
                Vector3 b = _hitBall - at;
                right = since < 0.07f ? new Vector3(b.x - side * 0.42f, Mathf.Clamp(b.y, 0.6f, 2.1f), Mathf.Clamp(b.z, 0.25f, 0.55f))
                    : _backhand ? new Vector3(0.5f, 1.5f, 0.3f) : new Vector3(-0.32f, 1.5f, 0.28f);
                twist = -side * 35f * Mathf.Clamp01(since / 0.12f);
                follow = 0.035f;
            }
            else if (_coming && contactIn < 0.75f)
            {
                // The take-back shows where the ball will be hit.
                right = _backhand ? new Vector3(-0.42f, 1f, 0.02f) : new Vector3(0.6f, 1.05f, -0.2f);
                left = _backhand ? new Vector3(-0.36f, 1.05f, 0.05f) : new Vector3(-0.2f, 1.2f, 0.35f);
                twist = side * 40f;
                dip = 0.13f;
                lean = side * 0.06f;
            }
            float k = 1f - Mathf.Exp(-dt / follow), slow = 1f - Mathf.Exp(-dt / 0.09f);
            _left = Vector3.Lerp(_left, left, k);
            _right = Vector3.Lerp(_right, right, k);
            puppet.dip = Mathf.Lerp(puppet.dip, dip, slow);
            puppet.bend = Mathf.Lerp(puppet.bend, bend, slow);
            puppet.lean = Mathf.Lerp(puppet.lean, lean + Mathf.Clamp(velocity.x * 0.02f, -0.12f, 0.12f), slow);
            puppet.twist = Mathf.Lerp(puppet.twist, twist, 1f - Mathf.Exp(-dt / 0.06f));
            puppet.left = _left;
            puppet.right = _right;
            puppet.stanceWidth = 0.24f;
            puppet.stanceDepth = 0.05f;
            puppet.position = World(at);
            puppet.yaw = Yaw;
            puppet.stride = velocity;
            puppet.Solve(dt);
        }
    }

    /// <summary>The flight of a tennis ball, known from the moment it is hit: an arc to the first bounce and a lower one after it.</summary>
    public struct BallFlight
    {
        public const float Gravity = 9.81f, Radius = 0.05f, Net = 0.95f;
        public Vector3 from, bounce;
        public float time, start;
        Vector3 _v, _after;
        public float Second { get; private set; }

        public static BallFlight To(Vector3 from, Vector3 landing, float time, float bounciness, float keep, float now)
        {
            landing.y = Radius;
            var f = new BallFlight { from = from, bounce = landing, time = time, start = now };
            f._v = (landing - from) / time;
            f._v.y = (landing.y - from.y) / time + 0.5f * Gravity * time;
            float down = Mathf.Abs(f._v.y - Gravity * time);
            f._after = new Vector3(f._v.x * keep, Mathf.Clamp(down * bounciness, 2.2f, 6.2f), f._v.z * keep);
            f.Second = time + 2f * f._after.y / Gravity;
            return f;
        }

        /// <summary>Where the ball is, some seconds after it was hit.</summary>
        public Vector3 At(float t)
        {
            if (t <= time) return from + _v * t + 0.5f * Gravity * t * t * Vector3.down;
            float s = t - time;
            return bounce + _after * s + 0.5f * Gravity * s * s * Vector3.down;
        }

        /// <summary>When it is over the net, and how high then.</summary>
        public float NetTime => Mathf.Abs(_v.z) < 0.01f ? -1f : (TennisAthlete.NetZ - from.z) / _v.z;
        public float NetHeight => At(NetTime).y;
        public float Speed => new Vector2(_v.x, _v.z).magnitude;

        /// <summary>The best moment to hit it back: after the bounce, at hip to chest height.</summary>
        public float Meet()
        {
            float top = time + _after.y / Gravity;
            float height = At(top).y;
            if (height < 1.1f) return top;
            // On the way down again, at 1.1 m.
            return top + Mathf.Sqrt(2f * (height - 1.1f) / Gravity) * 0.8f;
        }
    }
}
