using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Boks: a real fight in three rounds. Alone, the player looks through their own eyes at a rival who moves, guards,
    /// throws combinations and counters (<see cref="BoxerBrain"/>); the view leans and ducks with the player's head.
    /// Two players fight each other and are seen from the side, each boxer copying its player.
    /// There is nothing to hit but the other boxer: a punch lands where the hand really points (<see cref="Boxer.Meet"/>),
    /// a guard, a slip, a duck or a step makes it miss. Health and breath run down, a boxer without health goes to the
    /// floor and is counted out unless they get up (the player by working their arms); otherwise the judges decide.
    /// </summary>
    public sealed class BoxGame : ArcadeGame, IBotGame, IMultiBot
    {
        const int Rounds = 3;
        const float BreakSeconds = 4f, FinaleSeconds = 4f, CountStep = 0.95f, LineZ = 1.4f, SideZ = 2.2f;

        protected override string Title => "BOKS MEČ";
        protected override string HowTo =>
            "Prava borba: 3 runde ili nokaut. Udaraj protivnika!\nBLOK: ruke uz lice, za tijelo spusti laktove. IZMAK: nagni se. KROŠE: čučni.\nKad drži ruke visoko, udaraj u tijelo ili aperkatom. Čuvaj dah!";
        protected override bool TwoPlayers => true;
        protected override float RoundSeconds => 154f;
        protected override bool HandsUpIsAMove => true;
        protected override bool ClockRuns => !_boxers[0].down && !_boxers[1].down;
        protected override float ClockShown => Mathf.Clamp(_roundLength * (_round + 1) - PlayTime, 0f, _roundLength);
        protected override string RivalLine => $"{Rivals.Name("Boks", false)}  ·  {Rivals.Line("Boks")}";
        protected override Color Accent => Look.Orange;
        protected override ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Arena);
        protected override PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Character;

        readonly Boxer[] _boxers = { new HumanBoxer(null), new HumanBoxer(null) };
        BoxerBrain _brain;
        PoseCharacter _rival;
        PoseCharacter[] _people;
        readonly Transform[] _ownGloves = new Transform[2], _ownArms = new Transform[2], _rivalGloves = new Transform[2];
        readonly Transform[,] _peopleGloves = new Transform[2, 2];

        int _round;
        float _roundLength = 40f, _endAt = -1f, _viewDrop, _kick, _graceUntil;
        bool _resting, _over, _calledOut, _technical, _chosen;
        int _knockOut = -1, _lastCount, _brainCount;
        readonly int[] _cards = new int[2];
        string _rivalNote = "";
        Vector3 _view, _viewAt;

        readonly Image[] _health = new Image[2], _healthLag = new Image[2], _breath = new Image[2];
        readonly Text[] _names = new Text[2];
        Text _roundText;

        /// <summary>Two people against each other.</summary>
        public bool Versus { get; private set; }

        protected override void Build()
        {
            Ring();
            Bars();
            _people = new[] { Avatar.character, Avatar2 != null ? Avatar2.character : null };
            // The avatars would move the characters themselves; this game places them.
            Avatar.enabled = false;
            if (Avatar2 != null) Avatar2.enabled = false;
            for (int p = 0; p < 2; p++)
                for (int side = 0; side < 2 && _people[p] != null; side++)
                {
                    _peopleGloves[p, side] = PlayerAvatar.MakeGlove(side, PlayersView.Colors[p]);
                    HeldItem.Give(_people[p], side, _peopleGloves[p, side]);
                }
            _rival = TakeCharacter("Opponent 1");
            for (int side = 0; side < 2 && _rival != null; side++)
            {
                _rivalGloves[side] = PlayerAvatar.MakeGlove(side, new Color(0.1f, 0.22f, 0.6f));
                HeldItem.Give(_rival, side, _rivalGloves[side]);
            }
            // The player's own gloves and forearms, seen through their eyes.
            var skin = Outdoor.Paint(CharacterStyle.SkinTint(Profiles.Active(0).skin), 0.35f);
            for (int side = 0; side < 2; side++)
            {
                _ownGloves[side] = PlayerAvatar.MakeGlove(side, new Color(0.72f, 0.09f, 0.1f));
                _ownGloves[side].localScale = Vector3.one * 1.05f;
                _ownArms[side] = Neon.Shape("Forearm", Neon.Capsule, skin).transform;
            }
            NewBrain();
            ShowPeople(false);
        }

        void NewBrain()
        {
            _brain = new BoxerBrain(Rivals.Skill("Boks"), (BoxerBrain.Style)(Rivals.Index("Boks") % 3)) { name = Rivals.Name("Boks", false) };
            _boxers[1] = _brain;
        }

        void ShowPeople(bool versus)
        {
            for (int p = 0; p < 2; p++)
            {
                if (_people[p] != null) _people[p].gameObject.SetActive(versus);
                for (int side = 0; side < 2; side++)
                    if (_peopleGloves[p, side] != null) _peopleGloves[p, side].gameObject.SetActive(versus);
            }
            if (_rival != null) _rival.gameObject.SetActive(!versus);
            for (int side = 0; side < 2; side++)
            {
                if (_rivalGloves[side] != null) _rivalGloves[side].gameObject.SetActive(!versus);
                _ownGloves[side].gameObject.SetActive(false);
                _ownArms[side].gameObject.SetActive(false);
            }
        }

        protected override void OnPlayersChosen()
        {
            Versus = PlayerCount > 1;
            HidePlayerScores();
            ShowScorePanel(false);
            _boxers[0] = new HumanBoxer(BodyOf(0)) { name = NameOf(0) };
            if (Versus)
            {
                _boxers[1] = new HumanBoxer(BodyOf(1)) { name = NameOf(1) };
                for (int p = 0; p < 2; p++) if (_people[p] != null) _people[p].SetShirt(PlayersView.Colors[p]);
            }
            else NewBrain();
            ShowPeople(Versus);
            _chosen = true;
            for (int p = 0; p < 2; p++) _names[p].text = _boxers[p].name;
            _health[0].color = Versus ? PlayersView.Colors[0] : Look.Green;
            _health[1].color = Versus ? PlayersView.Colors[1] : Look.Coral;
            Stage.View.fieldOfView = Versus ? 46f : 54f;
        }

        protected override void OnRoundStart()
        {
            ArcadeSfx.Crowd(0.24f);
            foreach (var boxer in _boxers) boxer.NewFight();
            _brain.Begin();
            _round = 0;
            _resting = _over = _calledOut = _technical = false;
            _knockOut = -1;
            _endAt = -1f;
            _viewDrop = _kick = 0f;
            _rivalNote = "";
            _cards[0] = _cards[1] = 0;
            _roundLength = Mathf.Max(8f, (RoundLength - FinaleSeconds) / Rounds);
            _roundText.text = $"RUNDA 1/{Rounds}";
            if (Versus) ShowBanner($"{_boxers[0].name}  vs  {_boxers[1].name}", Look.Orange, 2.6f);
            else ShowBanner($"{_brain.name}\n<size=44>{BoxerBrain.StyleNames[(int)_brain.style]}  ·  protivnik {Rivals.Index("Boks") + 1} od {Rivals.Count}</size>", Look.Orange, 2.6f);
            FileLog.Write($"[Box] Fight: {(Versus ? "two players" : $"{_brain.name}, {_brain.style}, skill {_brain.skill:0.00}")}, rounds of {_roundLength:0} s");
        }

        bool Fighting => !_over && !_resting && Time.time > _graceUntil && !_boxers[0].down && !_boxers[1].down;

        protected override void OnAnyFrame(float dt)
        {
            if (Paused) return;
            for (int p = 0; p < 2; p++) if (_boxers[p] is HumanBoxer { body: not null } human) human.Read(dt);
            if (!Versus) _brain.Think(_boxers[0], Current == Phase.Play && Fighting, dt);
            Show(dt);
            ShowBars(dt);
        }

        protected override void OnPlay(float dt)
        {
            foreach (var boxer in _boxers) boxer.Breathe(dt);
            if (_over)
            {
                if (Time.time > _endAt) FinishRound();
                return;
            }
            UpdateRound();
            if (_over) return;
            for (int p = 0; p < 2; p++) if (_boxers[p].down) { Count(p, dt); return; }
            for (int p = 0; p < 2; p++)
            {
                var a = _boxers[p];
                var d = _boxers[1 - p];
                if (a is HumanBoxer idle && !Fighting) idle.Forget();
                if (Fighting && a is HumanBoxer human && human.TryPunch(d))
                {
                    PoseRecorder.Action(p == 0 ? "punch" : "punch2");
                    // A little help sideways, so a punch at the head is not lost to a few centimetres of tracking noise.
                    float at = Boxer.ToBody(human.kind) ? d.hips.x : d.head.x;
                    human.aim.x = Mathf.MoveTowards(human.aim.x, at, Versus ? 0.1f : 0.14f);
                    if (d is BoxerBrain brain) brain.React(human);
                }
                if (a.striking && !a.landed && Time.time - a.strikeAt >= a.strikeTime)
                {
                    a.landed = true;
                    if (Fighting) Land(p);
                }
            }
        }

        // ---------- Rounds, counts and the end ----------

        void UpdateRound()
        {
            int now = Mathf.Min(Rounds, (int)(PlayTime / _roundLength));
            if (now != _round)
            {
                EndRound();
                if (now >= Rounds) { Finish(-1); return; }
                _round = now;
                _roundText.text = $"RUNDA {_round + 1}/{Rounds}";
                _calledOut = false;
                foreach (var boxer in _boxers)
                {
                    // The corner: breath back, a little health.
                    boxer.stamina = 1f;
                    boxer.health = Mathf.Min(1f, boxer.health + 0.18f);
                    boxer.roundDealt = 0f;
                    boxer.roundDowns = 0;
                    boxer.striking = false;
                }
            }
            _resting = _round > 0 && PlayTime - _round * _roundLength < BreakSeconds;
            if (_resting || _calledOut) return;
            _calledOut = true;
            ShowBanner($"RUNDA {_round + 1}", Look.Orange, 1.2f);
            ArcadeSfx.Play(ArcadeSfx.Bell, 0.9f);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 0.4f);
        }

        void EndRound()
        {
            var a = _boxers[0];
            var b = _boxers[1];
            // Ten for the better boxer, nine for the other, eight after a knock-down, as in real boxing.
            float lead = a.roundDealt - b.roundDealt + 0.4f * (b.roundDowns - a.roundDowns);
            int winner = Mathf.Abs(lead) < 0.03f ? -1 : lead > 0f ? 0 : 1;
            for (int p = 0; p < 2; p++) _cards[p] += p == winner || winner < 0 ? 10 : _boxers[p].roundDowns > 0 ? 8 : 9;
            ArcadeSfx.Play(ArcadeSfx.Bells, 0.8f);
            if (_round < Rounds - 1)
                ShowBanner($"RUNDA {_round + 1}: {(winner < 0 ? "IZJEDNAČENO" : _boxers[winner].name)}\n<size=48>suci  {_cards[0]} : {_cards[1]}</size>", winner == 0 ? Look.Green : Look.Orange, 2.6f);
            FileLog.Write($"[Box] Round {_round + 1}: dealt {a.roundDealt:0.00} : {b.roundDealt:0.00}, cards {_cards[0]}:{_cards[1]}, health {a.health:0.00} : {b.health:0.00}");
        }

        void KnockDown(int q)
        {
            var d = _boxers[q];
            d.down = true;
            d.downAt = Time.time;
            d.downs++;
            d.roundDowns++;
            d.getUp = 0f;
            d.striking = _boxers[1 - q].striking = false;
            _lastCount = 0;
            // A weak rival gets up once, a good one twice.
            _brainCount = d.downs > (_brain.skill < 0.42f ? 1 : 2) ? 99 : Mathf.RoundToInt(Mathf.Lerp(8f, 5f, _brain.skill) + Random.Range(0f, 1.9f));
            SlowMotion.Play();
            var fallen = Versus ? _people[q] : _rival;
            var hipsBone = fallen != null ? fallen.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips) : null;
            if (hipsBone != null) Replay.Mark(new Vector3(hipsBone.position.x, 0f, hipsBone.position.z), "NOKAUT", 5f, 1.3f, 0.7f, 3.6f, 40f);
            Shake(0.12f);
            ArcadeSfx.Play(ArcadeSfx.Thud, 1f, 0.7f);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 1f);
            Sparks.Drops(HeadWorld(q), new Color(0.85f, 0.9f, 0.95f, 0.8f), 40, 3f, 0.02f);
            ShowBanner("NA PODU!", Look.Coral, 1.1f);
            FileLog.Write($"[Box] P{q + 1} down ({d.downs}) in round {_round + 1}");
        }

        void Count(int q, float dt)
        {
            var d = _boxers[q];
            int count = Mathf.FloorToInt((Time.time - d.downAt - 1.1f) / CountStep) + 1;
            // Three times on the floor: the referee stops it.
            if (d.downs >= 3 && count >= 1) { _technical = true; Finish(1 - q); return; }
            var human = d as HumanBoxer;
            if (human != null)
            {
                // Up again by working the arms, harder every time.
                d.getUp += human.Effort * dt / (1.3f + 0.9f * d.downs);
                if (count >= 2 && d.getUp >= 1f) { Up(q); return; }
            }
            else if (count >= _brainCount) { Up(q); return; }
            if (count < 1 || count == _lastCount) return;
            _lastCount = count;
            if (count > 9) { Finish(1 - q); return; }
            string call = human != null ? $"{count}\n<size=48>DIGNI SE! Brzo mlati rukama  {Mathf.RoundToInt(Mathf.Clamp01(d.getUp) * 100f)}%</size>" : count.ToString();
            ShowBanner(call, count > 6 ? Look.Coral : Color.white, CountStep + 0.1f);
            ArcadeSfx.Play(ArcadeSfx.Tick, 0.9f, 0.8f);
        }

        void Up(int q)
        {
            var d = _boxers[q];
            d.down = false;
            d.health = 0.5f - 0.1f * d.downs;
            d.stamina = 0.65f;
            d.staggerUntil = d.exposedUntil = 0f;
            _graceUntil = Time.time + 1.3f;
            if (d is HumanBoxer human) human.Recentre();
            ShowBanner("BORBA!", Look.Green, 0.9f);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 0.7f);
            FileLog.Write($"[Box] P{q + 1} up again");
        }

        void Finish(int knockOutBy)
        {
            if (_over) return;
            _knockOut = knockOutBy;
            _over = true;
            _endAt = Time.time + FinaleSeconds;
            foreach (var boxer in _boxers) boxer.down = false;
            int winner = Winner();
            string how = knockOutBy >= 0 ? (_technical ? "TEHNIČKI NOKAUT!" : "NOKAUT!") : "ODLUKA SUDACA";
            ShowBanner($"{how}\n<size=60>{(winner < 0 ? "NERIJEŠENO" : _boxers[winner].name)}{(knockOutBy < 0 ? $"  {_cards[0]} : {_cards[1]}" : "")}</size>",
                winner == 0 || Versus ? Look.Yellow : Look.Coral, FinaleSeconds);
            ArcadeSfx.Play(ArcadeSfx.Bells, 0.8f);
            ArcadeSfx.Play(ArcadeSfx.Cheer, 1f);
            ArcadeSfx.Play(ArcadeSfx.Sting, 0.8f);
            if (!Versus)
            {
                if (winner == 1) _brain.Celebrate(true);
                _rivalNote = Rivals.Book("Boks", winner == 0, false);
                if (winner == 0) AddPoints(0, knockOutBy == 0 ? 500 : 300);
            }
            FileLog.Write($"[Box] Fight over: {how}, winner {(winner < 0 ? "none" : $"P{winner + 1}")}, {Stats(0)} | {Stats(1)}");
        }

        protected override void OnRoundEnd() => ArcadeSfx.Crowd(0.1f);

        // ---------- A punch arrives ----------

        void Land(int p)
        {
            int q = 1 - p;
            var a = _boxers[p];
            var d = _boxers[q];
            var outcome = d.Meet(a);
            Vector3 at = Boxer.ToBody(a.kind) ? World(q, new Vector3(d.hips.x, 1.22f, 0.14f)) : HeadWorld(q);
            bool own = !Versus && q == 0;
            // Caught while punching or out of position.
            bool counter = d is BoxerBrain { Open: true } || Time.time < d.exposedUntil || (d.striking && !d.landed);
            float damage = 0f;
            switch (outcome)
            {
                case Boxer.Outcome.Missed:
                    d.dodges++;
                    a.exposedUntil = Time.time + 0.4f;
                    a.chain = 0;
                    ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.5f, 1.3f);
                    // Only a real move earns the call, not a punch that was wide.
                    if (d.Ducked || Mathf.Abs(d.head.x - d.hips.x) > 0.1f || own) Popup("IZMAK!", at + Vector3.up * 0.25f, Look.Mint, 46, 0.6f);
                    break;
                case Boxer.Outcome.Blocked:
                    d.blocks++;
                    a.chain = 0;
                    damage = Boxer.Damage(a.kind, a.hand) * 0.12f;
                    d.stamina = Mathf.Max(0f, d.stamina - 0.07f);
                    ArcadeSfx.Play(ArcadeSfx.Thud, 0.55f, 1.5f);
                    Shake(own ? 0.03f : 0.01f);
                    if (d.stamina < 0.03f)
                    {
                        // Hiding behind the gloves does not work for ever.
                        d.exposedUntil = Time.time + 1.1f;
                        Popup("BLOK PROBIJEN!", at + Vector3.up * 0.25f, Look.Coral, 60, 0.9f);
                    }
                    else Popup("BLOK", at + Vector3.up * 0.25f, Color.white, 40, 0.45f);
                    if (d is BoxerBrain brain) brain.Blocked();
                    break;
                default:
                    damage = Boxer.Damage(a.kind, a.hand) * (outcome == Boxer.Outcome.Partly ? 0.5f : 1f) * a.Power
                        * Mathf.Lerp(0.8f, 1.35f, Mathf.InverseLerp(1.2f, 5f, a.speed)) * (counter ? Boxer.CounterTimes : 1f);
                    int chain = a.Chain(a.hand);
                    damage *= 1f + 0.12f * Mathf.Min(chain - 1, 4);
                    a.hits++;
                    if (counter) a.counters++;
                    Impact(p, a, d, at, counter, chain, own);
                    break;
            }
            if (!Versus) damage *= p == 0 ? 1f / Mathf.Lerp(0.75f, 1.45f, _brain.skill) : Mathf.Lerp(0.6f, 1.3f, _brain.skill);
            d.health -= damage;
            a.dealt += damage;
            a.roundDealt += damage;
            if (damage > 0f) d.lastHitAt = Time.time;
            if (p == 0 || Versus) AddPoints(p, Mathf.RoundToInt(damage * 1000f));
            FileLog.Write($"[Box] P{p + 1} {(a.hand == 0 ? "left" : "right")} {a.kind} {a.speed:0.0} m/s: {outcome}{(counter ? " counter" : "")} -{damage:0.000} (P{q + 1} head {d.head.x:0.00} aim {a.aim.x:0.00}, duck {d.standHead - d.head.y:0.00}, "
                + $"guard {(d.high[0] ? "H" : d.low[0] ? "L" : "-")}{(d.high[1] ? "H" : d.low[1] ? "L" : "-")}, health {d.health:0.00}, breath {a.stamina:0.00})");
            if (d.health > 0f) return;
            d.health = 0f;
            KnockDown(q);
        }

        void Impact(int p, Boxer a, Boxer d, Vector3 at, bool counter, int chain, bool own)
        {
            var color = Versus ? PlayersView.Colors[p] : Look.Yellow;
            float weight = Boxer.Damage(a.kind, a.hand) * a.Power;
            d.jolt = Mathf.Clamp01(0.35f + weight * 7f);
            // A hook from the hitter's left knocks the head to the hitter's right, the other's left.
            d.joltSide = (a.hand == 0 ? -1f : 1f) * (a.kind is PunchKind.Hook or PunchKind.BodyHook ? 1f : 0.35f);
            if (Boxer.ToBody(a.kind)) d.stamina = Mathf.Max(0f, d.stamina - 0.13f);
            if (counter && a.kind is (PunchKind.Hook or PunchKind.Uppercut) && d.health < 0.75f && !d.Staggered)
            {
                d.staggerUntil = Time.time + (d is HumanBoxer ? 0.55f : 1.1f);
                Popup("ZALJULJAN!", at + Vector3.up * 0.4f, Look.Orange, 58, 0.9f);
                ArcadeSfx.Play(ArcadeSfx.Cheer, 0.6f);
            }
            if (d is BoxerBrain brain) brain.Shaken();
            var sound = Boxer.ToBody(a.kind) ? ArcadeSfx.BodyShot : a.kind == PunchKind.Straight ? (a.hand == 0 ? ArcadeSfx.Jab : ArcadeSfx.Cross) : ArcadeSfx.Hook;
            ArcadeSfx.Play(sound, 1f, Random.Range(0.92f, 1.08f) * (own ? 0.85f : 1f));
            Sparks.Drops(at, new Color(0.85f, 0.9f, 0.95f, 0.7f), own ? 6 : 14, 2.4f, 0.014f);
            if (own)
            {
                _kick = d.jolt;
                Shake(0.08f);
                FlashScreen(new Color(0.75f, 0.08f, 0.06f), 0.16f + weight * 2f);
                return;
            }
            Shake(0.03f + weight * 0.3f);
            // The name of the punch and what it brings, so the player learns the moves.
            int points = Mathf.RoundToInt(Boxer.Points(a.kind, a.hand) * (counter ? Boxer.CounterTimes : 1f));
            Popup($"{Boxer.Call(a.kind, a.hand)} +{points}", at + Vector3.up * 0.15f, Color.white, 44, 0.6f);
            if (counter) Popup("KONTRA!", at + Vector3.up * 0.32f, color, 60, 0.7f);
            else if (chain >= 3) Popup($"KOMBINACIJA x{chain}", at + Vector3.up * 0.32f, color, 56, 0.7f);
            if (chain >= 3 || counter) ArcadeSfx.Play(ArcadeSfx.Cheer, 0.3f);
        }

        // ---------- What is seen ----------

        Vector3 Origin(int p) => Versus ? new Vector3((p == 0 ? -0.5f : 0.5f) * Boxer.Distance, 0.1f, SideZ) : new Vector3(0f, 0.1f, p == 0 ? LineZ : LineZ + Boxer.Distance);
        float Yaw(int p) => Versus ? (p == 0 ? 90f : -90f) : p == 0 ? 0f : 180f;
        Vector3 World(int p, Vector3 local) => Origin(p) + Quaternion.Euler(0f, Yaw(p), 0f) * local;
        Vector3 HeadWorld(int p) => World(p, new Vector3(_boxers[p].head.x, _boxers[p].head.y, 0.1f));

        void Show(float dt)
        {
            if (Versus) { ShowVersus(dt); return; }
            if (_rival != null)
            {
                var puppet = _brain.puppet;
                puppet.position = World(1, _brain.local);
                puppet.yaw = 180f;
                puppet.Solve(dt);
                _rival.pose = puppet.joints;
                _rival.yaw = 180f;
                _rival.floor = 0.1f;
                Fall(_rival, 1, dt);
            }
            for (int side = 0; side < 2; side++) OwnGlove(side);
            FirstPerson(dt);
        }

        void Fall(PoseCharacter person, int p, float dt)
        {
            var boxer = _boxers[p];
            bool lies = boxer.down || (_over && _knockOut == 1 - p);
            person.tip = Mathf.MoveTowards(person.tip, lies ? 86f : 0f, dt * (lies ? Mathf.Lerp(60f, 330f, person.tip / 60f) : 110f));
        }

        void OwnGlove(int side)
        {
            var me = _boxers[0];
            bool seen = _chosen && me is HumanBoxer { body: not null } h && h.body.Weight > 0.05f && !me.down && !(_over && _knockOut == 1);
            _ownGloves[side].gameObject.SetActive(seen);
            _ownArms[side].gameObject.SetActive(seen);
            if (!seen) return;
            float s = side == 0 ? -1f : 1f;
            Vector3 g = me.gloves[side];
            g.z = Mathf.Max(g.z, 0.24f);
            // In guard the gloves are drawn lower and apart, framing the rival instead of hiding him on the screen.
            float strike = me.striking && me.hand == side ? me.Extension : 0f;
            g += new Vector3(s * 0.15f, -0.2f, 0f) * (1f - strike);
            if (me.striking && me.hand == side)
            {
                float e = me.Extension;
                var end = new Vector3(-me.aim.x, me.aim.y - 0.04f, Boxer.Distance - 0.2f);
                if (me.kind == PunchKind.Hook) end += new Vector3(s * 0.4f * (1f - e), 0f, 0f);
                if (me.kind == PunchKind.Uppercut) end += Vector3.down * 0.35f * (1f - e);
                g = Vector3.Lerp(g, end, e);
            }
            // Slightly lower than life: the eyes look over the gloves, not into them.
            Vector3 glove = World(0, g + Vector3.down * 0.07f), elbow = World(0, new Vector3(me.hips.x + s * 0.32f, 1.12f, g.z - 0.22f));
            Vector3 along = (glove - elbow).normalized;
            _ownGloves[side].SetPositionAndRotation(glove, Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward + Vector3.down * 0.3f, along), along));
            _ownArms[side].SetPositionAndRotation(glove - along * 0.17f, Quaternion.FromToRotation(Vector3.up, along));
            _ownArms[side].localScale = new Vector3(0.085f, 0.16f, 0.085f);
        }

        /// <summary>The camera is the player's head: it leans, ducks, is knocked back, and lies on the canvas after a knock-down.</summary>
        void FirstPerson(float dt)
        {
            var me = _boxers[0];
            _kick = Mathf.MoveTowards(_kick, 0f, dt * 3.5f);
            bool lost = me.down || (_over && _knockOut == 1);
            _viewDrop = Mathf.MoveTowards(_viewDrop, lost ? 1f : 0f, dt * (lost ? 2.2f : 1.1f));
            float duck = Mathf.Max(0f, me.standHead - me.head.y);
            Vector3 eye = World(0, new Vector3(Mathf.Clamp(me.head.x, -0.6f, 0.6f), 1.7f - duck, -0.2f - _kick * 0.12f));
            Vector3 look = World(1, new Vector3(_brain.local.x * 0.6f, 1.5f - duck * 0.3f + _kick * 0.12f, 0f));
            if (_viewDrop > 0f)
            {
                float k = Mathf.SmoothStep(0f, 1f, _viewDrop);
                eye = Vector3.Lerp(eye, World(0, new Vector3(0.25f, 0.42f, -0.75f)), k);
                look = Vector3.Lerp(look, World(1, new Vector3(0f, 1.55f, 0f)), k);
            }
            if (Current == Phase.Ready || CountingDown)
            {
                // The entrance: close by the rival's face, then back into the own corner.
                float back = CountingDown ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, 0.4f, CountdownLeft)) : 0f;
                Vector3 close = World(1, new Vector3(0.75f + Mathf.Sin(Time.time * 0.25f) * 0.25f, 1.5f, 1.15f));
                eye = Vector3.Lerp(close, eye, back);
                look = Vector3.Lerp(World(1, new Vector3(-0.15f, 1.5f, 0f)), look, back);
            }
            else if (_over && _knockOut != 1)
            {
                // After the fight the view rises and backs away.
                float k = Mathf.SmoothStep(0f, 1f, (Time.time - (_endAt - FinaleSeconds) - 0.8f) / 2.2f);
                eye = Vector3.Lerp(eye, World(0, new Vector3(0.9f, 2.1f, -1.3f)), k);
                look = Vector3.Lerp(look, World(1, new Vector3(0f, 0.8f, 0f)), k);
            }
            float follow = 1f - Mathf.Exp(-dt / 0.045f);
            if (_view == Vector3.zero) { _view = eye; _viewAt = look; }
            _view = Vector3.Lerp(_view, eye, follow);
            _viewAt = Vector3.Lerp(_viewAt, look, follow);
            PlaceCamera(_view, _viewAt);
        }

        void ShowVersus(float dt)
        {
            for (int p = 0; p < 2; p++)
            {
                var person = _people[p];
                if (person == null || _boxers[p] is not HumanBoxer boxer) continue;
                float forward = p == 0 ? 1f : -1f, lunge = 0.36f * boxer.Extension - 0.12f * boxer.jolt;
                person.source = boxer.body;
                person.yaw = Yaw(p);
                person.turnPivot = new Vector3(boxer.BaseX, 0f, 0f);
                person.offset = Origin(p) - new Vector3(boxer.BaseX, 0f, 0f) + Vector3.right * (forward * lunge);
                person.strike = (boxer.hand, World(1 - p, new Vector3(boxer.aim.x, boxer.aim.y - 0.05f, 0.1f)), boxer.Extension);
                Fall(person, p, dt);
                // The head snaps back when it is hit.
                if (!boxer.down && !_over && boxer.jolt > 0.01f) person.tip = Mathf.Max(person.tip, boxer.jolt * 9f);
            }
            // From the side, slowly drifting; at the start the view comes down from the seats.
            Vector3 eye = new Vector3(Mathf.Sin(Time.time * 0.2f) * 0.35f, 1.55f, SideZ - 2.75f);
            if (CountingDown) eye += new Vector3(0f, 0.7f, -1.2f) * Mathf.SmoothStep(0f, 1f, CountdownLeft / 2.5f);
            PlaceCamera(eye, new Vector3(0f, 1.2f, SideZ));
        }

        void Bars()
        {
            for (int p = 0; p < 2; p++)
            {
                bool right = p == 1;
                var back = Look.HudPill(ScreenRoot, right ? "Rival" : "You", 22f);
                UiKit.Place(back.rectTransform, new Vector2(0.5f, 1f), new Vector2(right ? 300f : -300f, -30f), new Vector2(380f, 104f));
                _names[p] = Look.Text(back.transform, "", 26, Color.white, right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                UiKit.Place(_names[p].rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(340f, 34f));
                Image Fill(string name, float y, float height, Color color, Color track)
                {
                    var t = Look.Image(back.transform, name + " Track", Look.Round, track, true);
                    Look.Radius(t, height * 0.5f);
                    UiKit.Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(340f, height));
                    var fill = Look.Image(t.transform, name, Look.Round, color, true);
                    Look.Radius(fill, height * 0.5f);
                    fill.rectTransform.anchorMin = Vector2.zero;
                    fill.rectTransform.anchorMax = Vector2.one;
                    fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
                    // Both bars empty towards the outside, away from the round sign.
                    fill.rectTransform.pivot = new Vector2(right ? 0f : 1f, 0.5f);
                    return fill;
                }
                _healthLag[p] = Fill("Lost", -42f, 24f, new Color(1f, 1f, 1f, 0.75f), new Color(0f, 0f, 0f, 0.35f));
                _health[p] = Fill("Health", -42f, 24f, right ? Look.Coral : Look.Green, Color.clear);
                _breath[p] = Fill("Breath", -76f, 12f, Look.Sky, new Color(0f, 0f, 0f, 0.35f));
            }
            var round = Look.HudPill(ScreenRoot, "Round", 20f);
            UiKit.Place(round.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(190f, 60f));
            _roundText = Look.Text(round.transform, "", 24, Color.white);
            UiKit.Fill(_roundText.rectTransform);
        }

        void ShowBars(float dt)
        {
            bool on = Current == Phase.Play || CountingDown;
            _roundText.transform.parent.gameObject.SetActive(on);
            for (int p = 0; p < 2; p++)
            {
                _health[p].transform.parent.parent.gameObject.SetActive(on);
                float health = Mathf.Clamp01(_boxers[p].health), lag = _healthLag[p].rectTransform.localScale.x, breath = Mathf.Clamp01(_boxers[p].stamina);
                _health[p].rectTransform.localScale = new Vector3(health, 1f, 1f);
                _healthLag[p].rectTransform.localScale = new Vector3(lag < health ? health : Mathf.MoveTowards(lag, health, dt * 0.35f), 1f, 1f);
                _breath[p].rectTransform.localScale = new Vector3(breath, 1f, 1f);
                _breath[p].color = breath < 0.25f ? Look.Orange : Look.Sky;
            }
        }

        void Ring()
        {
            var ring = new GameObject("Ring").transform;
            ring.SetParent(transform, false);
            Outdoor.Solid("Mat", Neon.Cube, Outdoor.Painted(CanvasTexture(), Color.white, 0.12f), ring, new Vector3(0f, 0.05f, 2.2f), new Vector3(7f, 0.1f, 7f), null, false);
            Outdoor.Solid("Apron", Neon.Cube, Outdoor.Paint(Color.white, 0.2f), ring, new Vector3(0f, 0.02f, 2.2f), new Vector3(7.6f, 0.04f, 7.6f), null, false);
            var corners = new[] { new Vector3(-3.4f, 0f, -1.3f), new Vector3(3.4f, 0f, -1.3f), new Vector3(-3.4f, 0f, 5.7f), new Vector3(3.4f, 0f, 5.7f) };
            var red = Outdoor.Paint(new Color(0.9f, 0.2f, 0.2f), 0.4f);
            var blue = Outdoor.Paint(new Color(0.2f, 0.4f, 0.9f), 0.4f);
            for (int i = 0; i < corners.Length; i++)
            {
                Outdoor.Solid("Post", Neon.Cylinder, Outdoor.Paint(new Color(0.85f, 0.87f, 0.9f), 0.6f), ring, corners[i] + Vector3.up * 0.8f, new Vector3(0.12f, 0.8f, 0.12f));
                Outdoor.Solid("Corner Pad", Neon.Cube, i % 3 == 0 ? red : blue, ring, corners[i] + Vector3.up * 1.0f, new Vector3(0.22f, 1.2f, 0.22f));
            }
            var ropes = new[] { Outdoor.Paint(new Color(0.62f, 0.08f, 0.08f), 0.4f), Outdoor.Paint(new Color(0.8f, 0.8f, 0.78f), 0.4f), Outdoor.Paint(new Color(0.08f, 0.16f, 0.42f), 0.4f) };
            var steel = Outdoor.Paint(new Color(0.55f, 0.57f, 0.6f), 0.7f);
            foreach (float height in new[] { 0.55f, 0.95f, 1.35f })
                for (int i = 0; i < 4; i++)
                {
                    // Ropes on the far side and the two sides; none in front of the camera.
                    if (i == 0) continue;
                    Vector3 a = corners[i == 1 ? 0 : i == 2 ? 1 : 2], b = corners[i == 1 ? 2 : i == 2 ? 3 : 3];
                    var rope = ropes[height < 0.6f ? 2 : height < 1f ? 1 : 0];
                    // A rope sags a little between the posts: eight short pieces, and a steel turnbuckle at each end.
                    const int pieces = 8;
                    Vector3 On(float t) => Vector3.Lerp(a, b, t) + Vector3.up * (height - Mathf.Sin(t * Mathf.PI) * 0.035f);
                    for (int k = 0; k < pieces; k++)
                    {
                        Vector3 from = On(k / (float)pieces), to = On((k + 1f) / pieces), d = to - from;
                        Outdoor.Solid("Rope", Neon.Cylinder, rope, ring, (from + to) * 0.5f, new Vector3(0.045f, d.magnitude * 0.505f, 0.045f), Quaternion.FromToRotation(Vector3.up, d.normalized), false);
                    }
                    foreach (float t in new[] { 0.03f, 0.97f })
                        Outdoor.Solid("Turnbuckle", Neon.Cylinder, steel, ring, On(t), new Vector3(0.06f, 0.09f, 0.06f), Quaternion.FromToRotation(Vector3.up, (b - a).normalized), false);
                }
        }

        /// <summary>A worn blue-grey canvas: weave, scuffs, darker seams and our own name in the middle ring.</summary>
        static Texture2D CanvasTexture()
        {
            return Scenery.Texture("Canvas", 1024, 1024, (u, v) =>
            {
                float wear = Mathf.PerlinNoise(u * 5f + 3f, v * 5f) * 0.6f + Mathf.PerlinNoise(u * 19f, v * 17f + 9f) * 0.4f;
                float weave = Mathf.PerlinNoise(u * 420f, v * 420f);
                float scuff = Mathf.PerlinNoise(u * 60f + v * 25f, v * 6f + 40f);
                Color c = Color.Lerp(new Color(0.2f, 0.3f, 0.42f), new Color(0.32f, 0.42f, 0.53f), wear) * Mathf.Lerp(0.88f, 1.08f, weave);
                if (scuff > 0.72f) c = Color.Lerp(c, new Color(0.17f, 0.2f, 0.25f), (scuff - 0.72f) * 2.5f);
                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                if (Mathf.Abs(r - 0.24f) < 0.008f || Mathf.Abs(r - 0.265f) < 0.002f) c = Color.Lerp(c, new Color(0.8f, 0.8f, 0.78f), 0.6f + wear * 0.3f);
                if (Mathf.Abs(u - 0.33f) < 0.0012f || Mathf.Abs(u - 0.67f) < 0.0012f) c *= 0.7f;
                return c;
            });
        }

        // ---------- Results ----------

        protected override int Winner() => _knockOut >= 0 ? _knockOut : _cards[0] > _cards[1] ? 0 : _cards[1] > _cards[0] ? 1 : -1;

        string How => _knockOut >= 0 ? $"{(_technical ? "tehnički nokaut" : "nokaut")} u {_round + 1}. rundi" : $"suci {_cards[0]} : {_cards[1]}";

        string Stats(int p)
        {
            var b = _boxers[p];
            return $"{b.name}: pogodaka {b.hits}/{b.thrown}, blokova {b.blocks}, izmaka {b.dodges}, kontri {b.counters}, niz x{b.bestChain}";
        }

        protected override string ResultText(bool record, int best)
        {
            int winner = Winner();
            return $"{(winner == 0 ? "POBJEDA" : winner == 1 ? "PORAZ" : "NERIJEŠENO")}|{How}  ·  {_rivalNote}\n{Stats(0)}";
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            return $"{(winner < 0 ? "NERIJEŠENO" : $"{_boxers[winner].name} POBJEĐUJE")}|{How}\n{Stats(0)}\n{Stats(1)}";
        }

        // ---------- The simulated boxers for the editor test ----------

        public Vector3? BotHand(int side) => null;
        public float? BotStep() => 0f;
        public float BotLift() => 0f;

        readonly float[] _botPunchAt = new float[2];
        readonly int[] _botHand = new int[2];

        public void Drive(PoseSimulator[] simulators)
        {
            for (int p = 0; p < simulators.Length && p < 2; p++)
            {
                if (p == 1 && !Versus) break;
                if (_boxers[p] is HumanBoxer { body: not null } me) Bot(simulators[p], p, me, _boxers[1 - p], simulators.Length < 2 ? 0f : p == 0 ? -0.75f : 0.75f);
            }
        }

        void Bot(PoseSimulator simulator, int p, HumanBoxer me, Boxer foe, float home)
        {
            float x = home, lift = 0f, at = me.body.Hips.x;
            Vector3 left = new Vector3(at - 0.13f, 1.6f, 0.2f), right = new Vector3(at + 0.13f, 1.6f, 0.2f);
            void Low() { left = new Vector3(at - 0.14f, 1.25f, 0.3f); right = new Vector3(at + 0.14f, 1.25f, 0.3f); }
            if (me.down)
            {
                float swing = Mathf.Repeat(Time.time, 0.4f) < 0.2f ? 0.4f : -0.4f;
                BotDriver.Exact(simulator, left + Vector3.up * swing, right - Vector3.up * swing, home, 0f);
                return;
            }
            bool attack;
            if (foe is BoxerBrain brain)
            {
                bool comes = (brain.Winding && brain.WindupLeft < 0.4f) || brain.striking;
                if (comes && brain.Plan == PunchKind.Hook) lift = -0.3f;
                else if (comes && brain.Plan != PunchKind.Straight) Low();
                attack = !comes && me.stamina > 0.3f;
            }
            else
            {
                // Two bots: a while one attacks, then the other; the defender guards, ducks, steps or stands.
                int turn = Mathf.FloorToInt(PlayTime / 1.6f), how = turn / 2 % 4;
                attack = turn % 2 == p;
                if (!attack && how == 1) lift = -0.3f;
                if (!attack && how == 2) x = home + (p == 0 ? -0.35f : 0.35f);
                if (!attack && how == 3) Low();
            }
            if (attack)
            {
                float t = Time.time - _botPunchAt[p];
                if (t > 0.62f) { _botPunchAt[p] = Time.time; _botHand[p] = 1 - _botHand[p]; t = 0f; }
                if (t < 0.24f)
                {
                    int s = _botHand[p];
                    var target = new Vector3(at + (s == 0 ? -0.14f : 0.14f), foe.high[0] && foe.high[1] ? 1.25f : 1.55f, 0.58f);
                    if (s == 0) left = target; else right = target;
                }
            }
            BotDriver.Exact(simulator, left, right, x, lift, 3f);
        }

        public bool TestPassed(out string summary)
        {
            var a = _boxers[0];
            var b = _boxers[1];
            summary = $"{Stats(0)} | {Stats(1)} | cards {_cards[0]}:{_cards[1]}, dealt {a.dealt:0.00}:{b.dealt:0.00}, downs {a.downs}:{b.downs}, winner {Winner() + 1}, {How}{(Versus ? "" : $", skill {_brain.skill:0.00}")}";
            if (Versus) return a.hits + b.hits > 4 && a.blocks + b.blocks > 0 && a.dodges + b.dodges > 0;
            return a.hits > 5 && a.blocks + a.dodges > 2 && b.thrown > 5 && Winner() == 0;
        }
    }
}
