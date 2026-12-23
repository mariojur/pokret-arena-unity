using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>The punches of the ring. A straight goes down the middle, a hook round the guard, an uppercut through it, a body shot under it.</summary>
    /// <summary>Straight with the lead (left) hand is the jab, with the rear (right) hand the cross; Body is a straight to the body.</summary>
    public enum PunchKind { Straight, Hook, Uppercut, Body, BodyHook }

    /// <summary>
    /// One boxer in a fight, a person or the computer: where the head and hands are, the guard, breath and health.
    /// Each boxer has their own space: +x to their right, +y up, +z towards the other boxer, who stands
    /// <see cref="Distance"/> away; a point (x, y, z) of one is (-x, y, Distance - z) for the other.
    /// </summary>
    public class Boxer
    {
        public const float Distance = 1.25f;
        /// <summary>How far the head must leave the line of a punch, how deep a duck must be, and a step out of a body shot.</summary>
        public const float SlipRoom = 0.17f, DuckRoom = 0.14f, HookRoom = 0.26f, StepRoom = 0.2f;

        public string name = "";
        public float health = 1f, stamina = 1f;
        public Vector3 head = new Vector3(0f, 1.7f, 0f), hips = new Vector3(0f, 1f, 0f);
        public float standHead = 1.7f;
        /// <summary>Per hand (0 left, 1 right): held up by the head, or in front of the ribs.</summary>
        public readonly bool[] high = new bool[2], low = new bool[2];
        public readonly Vector3[] gloves = { new Vector3(-0.15f, 1.5f, 0.25f), new Vector3(0.15f, 1.5f, 0.25f) };

        // The punch on its way.
        public bool striking, landed;
        public PunchKind kind;
        public int hand;
        public float strikeAt, speed;
        /// <summary>Where the punch goes, in the other boxer's space.</summary>
        public Vector3 aim;
        /// <summary>Seconds from the start of the punch until it lands, and until the hand is back.</summary>
        public float strikeTime = 0.1f, backTime = 0.2f;

        // After a hit: how hard the head is knocked back (0..1) and to which side.
        public float jolt, joltSide;
        public float staggerUntil, exposedUntil, lastHitAt = -9f, lastPunchAt = -9f;
        public bool down;
        public float downAt, getUp;
        public int downs, roundDowns;

        // Numbers for the judges and the results.
        public int thrown, hits, blocks, dodges, counters, chain, bestChain;
        public float dealt, roundDealt, fastest;
        int _lastHand = -1;

        public bool Ducked => head.y < standHead - DuckRoom;
        public bool Staggered => Time.time < staggerUntil;
        /// <summary>0 at rest, 1 when the glove is at the end of the punch.</summary>
        public float Extension
        {
            get
            {
                if (!striking) return 0f;
                float t = Time.time - strikeAt;
                return t < strikeTime ? Mathf.SmoothStep(0f, 1f, t / strikeTime) : 1f - Mathf.SmoothStep(0f, 1f, (t - strikeTime) / backTime);
            }
        }

        /// <summary>A tired punch is a weak punch.</summary>
        public float Power => Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(0.05f, 0.55f, stamina));

        public static float Cost(PunchKind kind) => kind == PunchKind.Straight ? 0.05f : kind == PunchKind.Body ? 0.055f : 0.08f;

        // Points for a clean hit (boxing research, 23.12.): the jab is the quickest and easiest, hooks and uppercuts
        // are slower and open the boxer up. A counter gives 1.5 times as much. Damage is points / 1000.
        public const int JabPoints = 30, CrossPoints = 50, HookPoints = 70, UppercutPoints = 80, BodyPoints = 40, BodyHookPoints = 60;
        public const float CounterTimes = 1.5f;

        /// <summary>The lead hand: the left for a right-handed (orthodox) boxer.</summary>
        public const int LeadHand = 0;

        public static int Points(PunchKind kind, int hand) => kind switch
        {
            PunchKind.Straight => hand == LeadHand ? JabPoints : CrossPoints,
            PunchKind.Hook => HookPoints,
            PunchKind.Uppercut => UppercutPoints,
            PunchKind.Body => BodyPoints,
            _ => BodyHookPoints,
        };

        public static float Damage(PunchKind kind, int hand) => Points(kind, hand) / 1000f;

        public static bool ToBody(PunchKind kind) => kind is PunchKind.Body or PunchKind.BodyHook;

        public static string Call(PunchKind kind, int hand) => kind switch
        {
            PunchKind.Straight => hand == LeadHand ? "DŽEB" : "KROS",
            PunchKind.Hook => "KROŠE",
            PunchKind.Uppercut => "APERKAT",
            PunchKind.Body => "U TIJELO",
            _ => "KROŠE U TIJELO",
        };

        public void Strike(PunchKind what, int with, Vector3 at, float fast, float time)
        {
            striking = true;
            landed = false;
            kind = what;
            hand = with;
            aim = at;
            speed = fast;
            strikeAt = lastPunchAt = Time.time;
            strikeTime = time;
            stamina = Mathf.Max(0f, stamina - Cost(what));
            thrown++;
            fastest = Mathf.Max(fastest, fast);
        }

        /// <summary>Breath comes back while the hands rest, health slowly while nothing lands.</summary>
        public void Breathe(float dt)
        {
            if (Time.time - lastPunchAt > 0.45f) stamina = Mathf.Min(1f, stamina + dt * 0.16f);
            if (Time.time - lastHitAt > 4f && !down) health = Mathf.Min(1f, health + dt * 0.008f);
            jolt = Mathf.MoveTowards(jolt, 0f, dt * 3.2f);
            if (striking && Time.time - strikeAt > strikeTime + backTime) striking = false;
        }

        public int Chain(int with)
        {
            chain = _lastHand != with && Time.time - _chainAt < 1.1f ? chain + 1 : 1;
            _lastHand = with;
            _chainAt = Time.time;
            bestChain = Mathf.Max(bestChain, chain);
            return chain;
        }
        float _chainAt = -9f;

        public enum Outcome { Missed, Blocked, Partly, Hit }

        /// <summary>What happens when <paramref name="p"/>'s punch arrives here: only where this boxer's head, body and hands are now counts.</summary>
        public Outcome Meet(Boxer p)
        {
            // The other boxer's left hand comes at this one's right side.
            int side = 1 - p.hand;
            bool open = Staggered || Time.time < exposedUntil;
            float off = Mathf.Abs(head.x - p.aim.x);
            switch (p.kind)
            {
                case PunchKind.Straight:
                    if (off > SlipRoom || Ducked) return Outcome.Missed;
                    if (open) return Outcome.Hit;
                    return high[0] && high[1] ? Outcome.Blocked : high[0] || high[1] ? Outcome.Partly : Outcome.Hit;
                case PunchKind.Hook:
                    // Under it, or well away to the side it goes to.
                    if (Ducked || off > HookRoom) return Outcome.Missed;
                    return !open && high[side] ? Outcome.Blocked : Outcome.Hit;
                case PunchKind.Uppercut:
                    if (off > SlipRoom) return Outcome.Missed;
                    return !open && low[0] && low[1] ? Outcome.Blocked : Outcome.Hit;
                default:
                    if (Mathf.Abs(hips.x - p.aim.x) > StepRoom) return Outcome.Missed;
                    return !open && low[side] ? Outcome.Blocked : Outcome.Hit;
            }
        }

        public void NewFight()
        {
            health = stamina = 1f;
            striking = down = false;
            jolt = staggerUntil = exposedUntil = getUp = 0f;
            lastHitAt = lastPunchAt = -9f;
            downs = roundDowns = thrown = hits = blocks = dodges = counters = chain = bestChain = 0;
            dealt = roundDealt = fastest = 0f;
        }
    }

    /// <summary>
    /// The player as a boxer. A punch is a fast hand: towards the camera (straight; low, a body shot), sideways across
    /// (hook) or upwards from below (uppercut). It lands where the hand really points: aim beside the head and it misses.
    /// </summary>
    public sealed class HumanBoxer : Boxer
    {
        public readonly BodySpace body;
        int _seen;
        float _baseX;
        bool _placed;
        public float BaseX => _baseX;
        /// <summary>How hard the arms work, for getting up again after a knock-down.</summary>
        public float Effort { get; private set; }

        public HumanBoxer(BodySpace body) => this.body = body;

        public void Read(float dt)
        {
            if (!body.Visible) { high[0] = high[1] = low[0] = low[1] = false; Effort = 0f; return; }
            if (!_placed) { _baseX = body.Hips.x; standHead = body.Head.y; _placed = true; }
            // The spot they box from follows slowly: walking about is followed, a slip or a step shows.
            _baseX = Mathf.Lerp(_baseX, body.Hips.x, 1f - Mathf.Exp(-dt / 2.2f));
            if (body.Rise > -0.07f) standHead = Mathf.Lerp(standHead, body.Head.y, 1f - Mathf.Exp(-dt / 1.5f));
            head = new Vector3(body.Head.x - _baseX, body.Head.y, 0f);
            hips = new Vector3(body.Hips.x - _baseX, body.Hips.y, 0f);
            float shoulders = body.Shoulders.y, effort = 0f;
            for (int side = 0; side < 2; side++)
            {
                Vector3 h = body.Hand(side);
                float forward = body.Forward(side);
                gloves[side] = new Vector3(h.x - _baseX, h.y, Mathf.Clamp(forward * 0.9f, 0.12f, 0.6f));
                bool busy = striking && hand == side;
                high[side] = !busy && h.y > shoulders - 0.03f && h.y < body.Head.y + 0.35f && Mathf.Abs(h.x - body.Head.x) < 0.32f;
                low[side] = !busy && !high[side] && h.y > body.Hips.y + 0.08f && h.y < shoulders && Mathf.Abs(h.x - body.Hips.x) < 0.32f;
                effort += Mathf.Clamp01((body.HandSpeed(side).magnitude + Mathf.Abs(body.ForwardSpeed(side)) - 0.8f) / 1.5f);
            }
            Effort = Mathf.Clamp01(effort);
        }

        /// <summary>Starts a punch when the player's movement shows one; true when one started.</summary>
        public bool TryPunch(Boxer foe)
        {
            if (!body.Motion.Next(MoveKind.Punch, ref _seen, out var move)) return false;
            if (!body.Visible || down || Staggered) return false;
            Strike(move.punch, move.side, Aim(move.punch, move.side), move.speed, 0.09f);
            return true;
        }

        /// <summary>Punches thrown before now do not count (a new round, after a count).</summary>
        public void Forget() => _seen = body.Motion.Now;

        /// <summary>
        /// Where the glove goes, in the other boxer's space. A straight ends in front of the own shoulder, so the way from there
        /// to the middle is taken off; what the player adds by turning or stepping to one side stays.
        /// </summary>
        public Vector3 Aim(PunchKind what, int side)
        {
            float x = body.Hand(side).x - _baseX;
            float own = side == 0 ? -0.14f : 0.14f;
            float at = what is PunchKind.Hook or PunchKind.BodyHook ? hips.x : (x - own) * 0.75f;
            return new Vector3(-Mathf.Clamp(at, -0.6f, 0.6f), ToBody(what) ? 1.2f : 1.66f, 0f);
        }

        /// <summary>For the knock-down: ready again after getting up.</summary>
        public void Recentre() { _placed = false; Forget(); }
    }
}
