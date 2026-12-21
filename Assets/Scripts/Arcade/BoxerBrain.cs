using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The computer's boxer. It moves, keeps a guard, shows each punch for a moment before it comes (shorter the better
    /// it is), throws combinations and feints, slips and blocks, counters after a block, tires, and learns: the punch the
    /// player throws most is the one it guards most. Its openings are real ones: the hand that punches does not guard.
    /// </summary>
    public sealed class BoxerBrain : Boxer
    {
        public enum Style { Technician, Attacker, Defender }
        public static readonly string[] StyleNames = { "TEHNIČAR", "NAPADAČ", "BRANIČ" };
        enum State { Stance, Windup, Strike, Recover, Slip, Down, Party }

        public readonly float skill;
        public readonly Style style;
        public readonly Puppet puppet = new Puppet();
        State _state;
        float _stateAt, _length, _nextAttack, _guardUntil, _slipX, _swayPhase, _countAt;
        bool _guardHigh = true, _feint, _party;
        int _combo, _comboLength;
        PunchKind _plan;
        int _planHand;
        readonly float[] _habit = new float[4];
        readonly Vector3[] _handsNow = { new Vector3(-0.16f, 1.52f, 0.28f), new Vector3(0.16f, 1.5f, 0.24f) };
        float _lean, _dip, _bend, _twist, _x;

        /// <summary>True while the next punch is being shown: what the player reads.</summary>
        public bool Winding => _state == State.Windup;
        public PunchKind Plan => _plan;
        public int PlanHand => _planHand;
        public float WindupLeft => _length - (Time.time - _stateAt);
        public bool Open => _state == State.Recover || Staggered;

        public BoxerBrain(float skill, Style style)
        {
            this.skill = skill;
            this.style = style;
        }

        float Between(float easy, float hard) => Mathf.Lerp(easy, hard, skill);

        void Go(State state, float length)
        {
            _state = state;
            _stateAt = Time.time;
            _length = length;
        }

        public void Begin()
        {
            NewFight();
            _party = false;
            System.Array.Clear(_habit, 0, 4);
            Rest(1.2f);
        }

        void Rest(float extra = 0f)
        {
            Go(State.Stance, 0f);
            float gap = Between(1.7f, 0.5f) * Random.Range(0.6f, 1.4f);
            if (style == Style.Attacker) gap *= 0.75f;
            if (style == Style.Defender) gap *= 1.25f;
            if (stamina < 0.3f) gap += 0.9f;
            _nextAttack = Time.time + gap + extra;
            _combo = 0;
        }

        /// <summary>Thinks and moves. <paramref name="fight"/>: the round is running and nobody is down.</summary>
        public void Think(Boxer foe, bool fight, float dt)
        {
            float t = Time.time - _stateAt;
            if (down) { Move(foe, dt); return; }
            if (Staggered && _state != State.Slip && _state != State.Party) { _combo = 0; Go(State.Recover, 0.1f); }
            switch (_state)
            {
                case State.Stance:
                    if (Time.time > _guardUntil)
                    {
                        // Where the player hits most is guarded most.
                        float head = _habit[0] + _habit[1] + 0.8f, body = _habit[2] + _habit[3] + 0.35f;
                        _guardHigh = Random.value < head / (head + body);
                        _guardUntil = Time.time + Random.Range(0.6f, 1.6f);
                    }
                    if (fight && Time.time > _nextAttack && stamina > 0.12f)
                    {
                        _comboLength = 1 + (Random.value < Between(0.15f, 0.8f) ? 1 : 0) + (Random.value < Between(0f, 0.6f) ? 1 : 0) + (style == Style.Attacker && Random.value < skill ? 1 : 0);
                        _combo = 0;
                        Choose(foe);
                    }
                    break;
                case State.Windup:
                    if (!fight) { Rest(); break; }
                    // The aim follows the player until just before the punch: slipping too early does not help.
                    if (WindupLeft > Between(0.34f, 0.16f)) _aimX = _plan == PunchKind.Body ? foe.hips.x : foe.head.x;
                    if (t < _length) break;
                    if (_feint) { _feint = false; Choose(foe, true); break; }
                    Strike(_plan, _planHand, new Vector3(_aimX, _plan == PunchKind.Body ? 1.2f : foe.head.y, 0f), Between(3f, 6f), Between(0.17f, 0.12f));
                    Go(State.Strike, strikeTime + 0.05f);
                    break;
                case State.Strike:
                    if (t < _length) break;
                    _combo++;
                    if (fight && _combo < _comboLength && stamina > 0.1f) Choose(foe);
                    else Go(State.Recover, Between(0.75f, 0.28f));
                    break;
                case State.Recover:
                    if (t > _length && !Staggered) Rest();
                    break;
                case State.Slip:
                    if (t > _length)
                    {
                        // A slipped punch leaves the player open: the good ones answer at once.
                        if (fight && Random.value < skill * 0.8f) { _combo = 0; _comboLength = 1; Choose(foe, true); }
                        else Rest();
                    }
                    break;
            }
            for (int side = 0; side < 2; side++)
            {
                bool busy = side == _planHand && _state is (State.Windup or State.Strike);
                bool guards = !busy && _state != State.Recover && _state != State.Party && !Staggered;
                high[side] = guards && _guardHigh;
                low[side] = guards && !_guardHigh;
            }
            Move(foe, dt);
        }

        float _aimX;

        void Choose(Boxer foe, bool quick = false)
        {
            float straight = style == Style.Technician ? 1.4f : 1f, hook = style == Style.Attacker ? 1f : 0.55f, upper = 0.25f, body = 0.5f;
            // Good boxers look at the guard: up means below or through it, down means at the head.
            bool up = foe.high[0] && foe.high[1];
            float reads = Between(0.2f, 2.2f);
            if (up) { upper += reads * 0.8f; body += reads; }
            else { straight += reads; hook += reads * 0.7f; }
            // Hooks catch one who only leans, straights one who ducks early.
            if (Mathf.Abs(foe.head.x - foe.hips.x) > 0.12f) hook += reads;
            float roll = Random.value * (straight + hook + upper + body);
            _plan = roll < straight ? PunchKind.Straight : roll < straight + hook ? PunchKind.Hook : roll < straight + hook + upper ? PunchKind.Uppercut : PunchKind.Body;
            _planHand = _combo > 0 ? 1 - _planHand : _plan == PunchKind.Straight && Random.value < 0.6f ? 0 : Random.Range(0, 2);
            _feint = !quick && _combo == 0 && Random.value < Mathf.Max(0f, skill - 0.45f) * 0.5f;
            _aimX = _plan == PunchKind.Body ? foe.hips.x : foe.head.x;
            float show = Between(0.85f, 0.42f) * (_combo > 0 ? 0.62f : 1f) * (quick ? 0.75f : 1f) * (_plan == PunchKind.Straight ? 0.92f : 1.08f);
            Go(State.Windup, show);
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.12f, _plan == PunchKind.Body ? 0.7f : 1f);
        }

        /// <summary>The player has started a punch: slip, bring the right guard, or be too late.</summary>
        public void React(Boxer foe)
        {
            for (int k = 0; k < 4; k++) _habit[k] *= 0.86f;
            int now = foe.kind switch { PunchKind.Straight => 0, PunchKind.Hook => 1, PunchKind.Uppercut => 2, _ => 3 };
            _habit[now] += 1f;
            if (down || Staggered || _state is State.Strike or State.Recover or State.Slip or State.Party) return;
            float fresh = Mathf.Lerp(0.5f, 1f, stamina), known = Mathf.Clamp01((_habit[now] - 1.5f) / 4f);
            float slip = (Between(0.04f, 0.26f) + known * skill * 0.25f) * fresh * (style == Style.Technician ? 1.3f : 1f);
            float block = (Between(0.15f, 0.55f) + known * Between(0.1f, 0.35f)) * fresh * (style == Style.Defender ? 1.35f : 1f);
            if (_state == State.Windup) { slip *= 0.3f; block *= 0.4f; }
            float roll = Random.value;
            if (roll < slip && foe.kind != PunchKind.Body)
            {
                _slipX = (Random.value < 0.5f ? -1f : 1f) * 0.32f;
                Go(State.Slip, 0.34f);
                // The body gets there as the punch does.
                head.x = hips.x + _slipX;
                return;
            }
            if (roll < slip + block)
            {
                _guardHigh = foe.kind is PunchKind.Straight or PunchKind.Hook;
                _guardUntil = Time.time + Random.Range(0.35f, 0.7f);
                if (_state != State.Windup) for (int side = 0; side < 2; side++) { high[side] = _guardHigh; low[side] = !_guardHigh; }
            }
        }

        /// <summary>After blocking the player's punch: a quick answer, more often the better it is.</summary>
        public void Blocked()
        {
            if (_state != State.Stance || Random.value > skill * 0.7f) return;
            _combo = 0;
            _comboLength = Random.value < skill ? 2 : 1;
            _nextAttack = Time.time + 0.05f;
        }

        /// <summary>Hit hard: a planned punch is lost.</summary>
        public void Shaken()
        {
            if (_state == State.Windup) Go(State.Recover, 0.35f);
        }

        public void Celebrate(bool on) { _party = on; if (on) Go(State.Party, 99f); else Rest(0.8f); }

        void Move(Boxer foe, float dt)
        {
            float t = Time.time - _stateAt, tired = 1f - stamina;
            _swayPhase += dt * Mathf.Lerp(3.4f, 2f, tired);
            float sway = down || _party ? 0f : Mathf.Sin(_swayPhase) * 0.07f;
            // Circles a little and stays in front of the player.
            float wantX = _party || down ? _x : -foe.hips.x * 0.5f + Mathf.Sin(Time.time * 0.7f) * 0.1f;
            _x = Mathf.MoveTowards(_x, wantX, dt * 0.5f);
            float lean = sway, dip = 0.05f + Mathf.Abs(Mathf.Cos(_swayPhase)) * 0.025f + tired * 0.03f, bend = 0.1f, twist = 12f, forward = 0f;
            Vector3 chin = new Vector3(0f, 1.52f, 0.27f);
            var hands = new[] { chin + new Vector3(-0.12f, 0.03f - tired * 0.05f, 0.03f), chin + new Vector3(0.12f, 0f - tired * 0.05f, 0f) };
            if (!_guardHigh)
                for (int side = 0; side < 2; side++) hands[side] = new Vector3(side == 0 ? -0.13f : 0.13f, 1.2f, 0.3f);
            float follow = 0.07f;
            float sideSign = _planHand == 0 ? -1f : 1f;
            Vector3 target = Vector3.zero;
            if (_state == State.Windup)
            {
                // Each punch is loaded in its own way, so it can be read.
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.05f, _length * 0.75f)));
                twist = Mathf.Lerp(twist, sideSign * 34f, k);
                hands[_planHand] = Vector3.Lerp(hands[_planHand], _plan switch
                {
                    PunchKind.Straight => new Vector3(sideSign * 0.24f, 1.5f, 0.02f),
                    PunchKind.Hook => new Vector3(sideSign * 0.52f, 1.5f, 0.1f),
                    PunchKind.Uppercut => new Vector3(sideSign * 0.26f, 1.02f, 0.1f),
                    _ => new Vector3(sideSign * 0.3f, 1.12f, 0f),
                }, k);
                if (_plan is PunchKind.Body or PunchKind.Uppercut) { dip += 0.13f * k; bend += 0.08f * k; }
                lean += sideSign * 0.08f * k;
            }
            else if (_state == State.Recover)
            {
                // Hands low and wide: the opening.
                hands[0] += new Vector3(-0.1f, -0.2f, 0.02f);
                hands[1] += new Vector3(0.1f, -0.22f, 0.02f);
                follow = 0.1f;
            }
            else if (_state == State.Slip) { lean = _slipX; dip += 0.1f; follow = 0.04f; }
            else if (_state == State.Party)
            {
                float wave = Mathf.Sin(Time.time * 7f) * 0.06f;
                hands[0] = new Vector3(-0.35f, 2.02f + wave, 0.05f);
                hands[1] = new Vector3(0.35f, 2.02f - wave, 0.05f);
                dip = 0.02f + Mathf.Abs(wave);
                bend = -0.02f;
                twist = 0f;
            }
            if (striking)
            {
                float e = Extension;
                float s = hand == 0 ? -1f : 1f;
                // At the other boxer's face or ribs, as seen from here.
                target = new Vector3(-aim.x * 0.8f, kind == PunchKind.Body ? 1.2f : aim.y - 0.06f, Distance - 0.28f - 0.36f);
                if (kind == PunchKind.Hook) target += new Vector3(s * 0.3f * (1f - e), 0f, -0.12f);
                if (kind == PunchKind.Uppercut) target += new Vector3(0f, -0.35f * (1f - e), -0.05f);
                forward = 0.36f * e;
                twist = Mathf.Lerp(twist, -s * 38f, e);
                bend += 0.08f * e;
                hands[hand] = Vector3.Lerp(hands[hand], target, e);
                follow = 0.02f;
            }
            if (Staggered)
            {
                lean += Mathf.Sin(Time.time * 6f) * 0.12f;
                dip += 0.06f;
                hands[0] = new Vector3(-0.25f, 1.15f, 0.2f);
                hands[1] = new Vector3(0.25f, 1.1f, 0.2f);
            }
            bend -= jolt * 0.3f;
            lean += joltSide * jolt * 0.22f;
            twist += joltSide * jolt * 25f;
            float quick = 1f - Mathf.Exp(-dt / follow);
            _lean = Mathf.Lerp(_lean, lean, 1f - Mathf.Exp(-dt / (_state == State.Slip ? 0.035f : 0.07f)));
            _dip = Mathf.Lerp(_dip, dip, 1f - Mathf.Exp(-dt / 0.07f));
            _bend = Mathf.Lerp(_bend, bend, 1f - Mathf.Exp(-dt / 0.045f));
            _twist = Mathf.Lerp(_twist, twist, 1f - Mathf.Exp(-dt / 0.05f));
            for (int side = 0; side < 2; side++)
            {
                // The hands move with the upper body, except the one on its way to the target.
                Vector3 place = hands[side] + (striking && side == hand ? Vector3.zero : new Vector3(_lean, -_dip, _bend - 0.1f));
                float f = striking && side == hand ? 1f - Mathf.Exp(-dt / 0.02f) : quick;
                _handsNow[side] = Vector3.Lerp(_handsNow[side], place, f);
                gloves[side] = _handsNow[side] + new Vector3(_x, 0f, forward);
            }
            hips = new Vector3(_x, 1f - _dip, 0f);
            standHead = 1.7f;
            // During a slip the head counts as out of the line from its start (it was decided when the punch began).
            head = new Vector3(_x + (_state == State.Slip ? _slipX : _lean), 1.72f - Mathf.Max(0f, _dip - 0.08f), 0f);

            var body = puppet;
            body.lean = _lean;
            body.dip = _dip;
            body.bend = _bend;
            body.twist = _twist;
            body.left = _handsNow[0];
            body.right = _handsNow[1];
            body.stanceDepth = 0.17f;
            body.stanceWidth = 0.2f;
            // Local place: x sideways, z the lunge; the game sets origin and yaw.
            local = new Vector3(_x, 0f, forward);
        }

        /// <summary>Where the feet are, in the own space.</summary>
        public Vector3 local;
    }
}
