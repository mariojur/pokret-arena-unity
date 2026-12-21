using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Boks for two: the two players stand side by side facing the TV, and on the TV their two boxers face each other
    /// in the ring. Each boxer copies its player (turned a quarter round), so a punch towards the TV goes at the other
    /// boxer and a step or lean to the side moves the boxer out of the line of the punch.
    /// <list type="bullet">
    /// <item>Punch: the hand moves fast towards the camera (straight) or fast across (hook), above the hips.
    /// Aimed at the head when the hand is at shoulder height or higher, otherwise at the body.</item>
    /// <item>Guard (block): both hands up in front of the face, not punching. Blocks head punches.</item>
    /// <item>Dodge: the head moved aside from where it usually is, or a duck. Escapes head punches;
    /// a step aside also escapes body punches.</item>
    /// <item>Points: head hit 15, body hit 10, block or dodge 5. A hit takes energy; at zero it is a knock-out.</item>
    /// </list>
    /// Everything the game sees goes to the log, so the thresholds can be tuned from real play.
    /// </summary>
    public sealed partial class BoxGame
    {
        /// <summary>Metres per second towards the camera for a straight punch, and across for a hook.</summary>
        const float StraightSpeed = 0.9f, HookSpeed = 1.6f;
        /// <summary>How far the head must leave its usual place to count as a dodge, and the duck depth.</summary>
        const float SlipDistance = 0.14f, DuckDepth = 0.12f, StepDistance = 0.2f;
        const float HeadDamage = 0.08f, BodyDamage = 0.05f, BoxerX = 0.75f, RingZ = 2.2f;
        static readonly Vector3 VersusCamera = new Vector3(0f, 1.6f, -0.3f), VersusLook = new Vector3(0f, 1.2f, RingZ);

        /// <summary>A match between two players instead of the pads.</summary>
        public bool Versus { get; private set; }
        public int Hits(int player) => _hits[player];
        public int Blocks(int player) => _blocks[player];
        public int Dodges(int player) => _dodges[player];
        public int KnockOut => _knockOut;

        readonly float[] _energy = { 1f, 1f }, _baseHead = new float[2], _baseHips = new float[2], _tintUntil = new float[2];
        readonly int[] _hits = new int[2], _blocks = new int[2], _dodges = new int[2], _thrown = new int[2];
        readonly bool[] _handReady = { true, true, true, true };
        readonly float[] _handThrownAt = { -9f, -9f, -9f, -9f };
        readonly Color[] _tint = new Color[2];
        int _knockOut = -1;
        float _endAt = -1f;
        PoseCharacter[] _boxers;

        void BuildVersus()
        {
            _boxers = new[] { Avatar != null ? Avatar.character : null, Avatar2 != null ? Avatar2.character : null };
            // Until a round for two starts, the boxers stay hidden: one player sees the ring through their own eyes.
            if (_boxers[0] != null) _boxers[0].gameObject.SetActive(false);
        }

        void ShowVersus(bool on)
        {
            if (_partner != null) _partner.gameObject.SetActive(!on);
            Avatar.gameObject.SetActive(!on);
            if (Avatar2 != null) Avatar2.gameObject.SetActive(false);
            for (int p = 0; p < 2; p++)
            {
                if (_boxers[p] == null) continue;
                _boxers[p].gameObject.SetActive(on);
                _boxers[p].SetShirt(PlayersView.Colors[p]);
            }
            if (_barLabels != null)
            {
                _barLabels[0].text = on ? NameOf(0) : "TI";
                _barLabels[1].text = on ? NameOf(1) : "SJENA";
                _playerBar.color = on ? PlayersView.Colors[0] : Look.Green;
                _partnerBar.color = on ? PlayersView.Colors[1] : Look.Coral;
                // For two, the players' scores sit at the top: the energy bars and the round move under them.
                for (int p = 0; p < 2; p++)
                {
                    var back = (RectTransform)(p == 0 ? _playerBar : _partnerBar).transform.parent.parent;
                    back.anchoredPosition = new Vector2(p == 0 ? -330f : 330f, on ? -170f : -66f);
                }
                ((RectTransform)_roundText.transform.parent).anchoredPosition = new Vector2(0f, on ? -170f : -160f);
            }
            if (on) PlaceCamera(VersusCamera, VersusLook);
        }

        void StartVersus()
        {
            for (int p = 0; p < 2; p++)
            {
                _energy[p] = 1f;
                _hits[p] = _blocks[p] = _dodges[p] = _thrown[p] = 0;
                var body = BodyOf(p);
                _baseHead[p] = body.Head.x;
                _baseHips[p] = body.Hips.x;
            }
            for (int k = 0; k < 4; k++) { _handReady[k] = true; _handThrownAt[k] = -9f; }
            _knockOut = -1;
            _endAt = -1f;
            if (_roundText != null) _roundText.text = "MEČ";
            FileLog.Write("[Box] Match for two starts");
        }

        /// <summary>Where a player's boxer stands, and the way it faces (+1: towards +x).</summary>
        static float BoxerSide(int player) => player == 0 ? -1f : 1f;

        void UpdateBoxers(float dt)
        {
            if (_boxers == null) return;
            for (int p = 0; p < 2; p++)
            {
                var boxer = _boxers[p];
                var body = BodyOf(p);
                if (boxer == null || body == null) continue;
                // The usual place of the head and hips follows slowly, so a quick slip shows but walking about does not.
                if (body.Visible)
                {
                    _baseHead[p] = Mathf.Lerp(_baseHead[p], body.Head.x, 1f - Mathf.Exp(-dt / 1.5f));
                    _baseHips[p] = Mathf.Lerp(_baseHips[p], body.Hips.x, 1f - Mathf.Exp(-dt / 1.5f));
                }
                float side = BoxerSide(p);
                boxer.source = body;
                // Player 1's boxer faces +x, player 2's faces -x: turned a quarter round from facing the TV.
                boxer.yaw = side < 0f ? 90f : -90f;
                boxer.turnPivot = new Vector3(_baseHips[p], 0f, 0f);
                boxer.offset = new Vector3(side * BoxerX - _baseHips[p], 0f, RingZ);
                boxer.tint = Time.time < _tintUntil[p] ? _tint[p] : Color.clear;
            }
            _playerBar.rectTransform.localScale = new Vector3(Mathf.Lerp(_playerBar.rectTransform.localScale.x, _energy[0], 1f - Mathf.Exp(-dt / 0.1f)), 1f, 1f);
            _partnerBar.rectTransform.localScale = new Vector3(Mathf.Lerp(_partnerBar.rectTransform.localScale.x, _energy[1], 1f - Mathf.Exp(-dt / 0.1f)), 1f, 1f);
        }

        void PlayVersus(float dt)
        {
            if (_endAt > 0f)
            {
                if (Time.time >= _endAt) { _endAt = -1f; FinishRound(); }
                return;
            }
            UpdateBouts();
            bool resting = Resting;
            for (int p = 0; p < 2; p++)
            {
                var body = BodyOf(p);
                if (!body.Visible) continue;
                for (int side = 0; side < 2; side++) TryThrow(p, side, body, resting);
            }
        }

        bool Guarding(BodySpace body)
        {
            float shoulders = body.Shoulders.y, head = body.Head.x;
            for (int side = 0; side < 2; side++)
            {
                Vector3 hand = body.Hand(side);
                if (hand.y < shoulders + 0.02f || Mathf.Abs(hand.x - head) > 0.35f || body.ForwardSpeed(side) > StraightSpeed) return false;
            }
            return true;
        }

        void TryThrow(int p, int side, BodySpace body, bool resting)
        {
            int k = p * 2 + side;
            Vector3 hand = body.Hand(side);
            float forward = body.ForwardSpeed(side), across = Mathf.Abs(body.HandSpeed(side).x);
            bool raised = hand.y > body.Hips.y + 0.25f;
            // A hand must come back (slow down) before it can punch again.
            if (!_handReady[k])
            {
                if (Time.time - _handThrownAt[k] > 0.35f && forward < 0.3f && across < 0.6f) _handReady[k] = true;
                return;
            }
            bool straight = forward > StraightSpeed;
            bool hook = across > HookSpeed;
            if (!raised || (!straight && !hook) || resting) return;
            _handReady[k] = false;
            _handThrownAt[k] = Time.time;
            _thrown[p]++;
            Land(p, side, hand.y >= body.Shoulders.y - 0.05f, straight ? "straight" : "hook", straight ? forward : across);
        }

        void Land(int p, int side, bool head, string kind, float speed)
        {
            int q = 1 - p;
            var defender = BodyOf(q);
            bool guard = Guarding(defender);
            float slip = Mathf.Abs(defender.Head.x - _baseHead[q]), step = Mathf.Abs(defender.Hips.x - _baseHips[q]);
            bool duck = defender.Rise < -DuckDepth;
            bool dodge = head ? slip > SlipDistance || duck : step > StepDistance;
            bool block = head && guard && !dodge;
            Vector3 at = new Vector3(BoxerSide(q) * BoxerX, head ? 1.75f : 1.25f, RingZ - 0.2f);
            string outcome;
            Pose.PoseRecorder.Action(p == 0 ? "punch" : "punch2");
            if (dodge)
            {
                _dodges[q]++;
                outcome = "dodged";
                AddScore(q, 5, at + Vector3.up * 0.3f, PlayersView.Colors[q], duck ? "ČUČANJ! +5" : "IZMAK! +5");
                ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.6f, 1.2f);
                _chain[p] = 0;
            }
            else if (block)
            {
                _blocks[q]++;
                outcome = "blocked";
                AddScore(q, 5, at + Vector3.up * 0.3f, PlayersView.Colors[q], "BLOK! +5");
                ArcadeSfx.Play(ArcadeSfx.Thud, 0.7f, 1.3f);
                Flash(q, new Color(0.4f, 0.7f, 1f, 0.5f));
                _chain[p] = 0;
            }
            else
            {
                _hits[p]++;
                outcome = "hit";
                int points = head ? 15 : 10;
                AddScore(p, points, at, PlayersView.Colors[p], head ? $"GLAVA! +{points}" : $"TIJELO! +{points}");
                _energy[q] = Mathf.Max(0f, _energy[q] - (head ? HeadDamage : BodyDamage));
                Landed(p, side, speed, at, PlayersView.Colors[p]);
                var sound = !head ? ArcadeSfx.BodyShot : kind == "hook" ? ArcadeSfx.Hook : side == 0 ? ArcadeSfx.Jab : ArcadeSfx.Cross;
                ArcadeSfx.Play(sound, 0.9f, Random.Range(0.95f, 1.1f));
                if (head && _chain[p] < 2) ArcadeSfx.Play(ArcadeSfx.Cheer, 0.25f);
                Burst(at, PlayersView.Colors[p], 24, 3f, 0.06f);
                Flash(q, new Color(1f, 0.25f, 0.2f, 0.6f));
                Shake(0.04f);
                if (_energy[q] <= 0f && _knockOut < 0)
                {
                    _knockOut = p;
                    AddScore(p, 100, at + Vector3.up * 0.4f, Look.Yellow, "K.O.! +100");
                    SlowMotion.Play();
                    Shake(0.1f);
                    Sparks.Drops(at, new Color(0.85f, 0.9f, 0.95f, 0.8f), 40, 3f, 0.02f);
                    ShowBanner($"K.O.! POBJEDNIK: {NameOf(p)}", PlayersView.Colors[p], 2.5f);
                    ArcadeSfx.Play(ArcadeSfx.Sting, 0.8f);
                    ArcadeSfx.Play(ArcadeSfx.Cheer, 1f);
                    ArcadeSfx.Play(ArcadeSfx.Bells, 0.7f);
                    Burst(at + Vector3.up * 0.5f, Look.Yellow, 60, 4f, 0.08f);
                    _finale = true;
                    _endAt = Time.time + 2.5f;
                }
            }
            FileLog.Write($"[Box] P{p + 1} {(side == 0 ? "left" : "right")} {kind} {speed:0.0} m/s to the {(head ? "head" : "body")}: {outcome} " +
                $"(P{q + 1} guard {guard}, slip {slip:0.00}, step {step:0.00}, rise {defender.Rise:0.00}, energy {_energy[q]:0.00})");
        }

        void Flash(int player, Color color)
        {
            _tint[player] = color;
            _tintUntil[player] = Time.time + 0.25f;
        }

        void EndVersus()
        {
            FileLog.Write($"[Box] Match over: P1 hits {_hits[0]}/{_thrown[0]} blocks {_blocks[0]} dodges {_dodges[0]} energy {_energy[0]:0.00}; " +
                $"P2 hits {_hits[1]}/{_thrown[1]} blocks {_blocks[1]} dodges {_dodges[1]} energy {_energy[1]:0.00}; knock-out by {(_knockOut < 0 ? "nobody" : $"P{_knockOut + 1}")}");
        }

        /// <summary>A knock-out wins; otherwise points, then energy.</summary>
        protected override int Winner()
        {
            if (!Versus) return base.Winner();
            int winner = MatchWinner();
            if (winner >= 0) return winner;
            if (Mathf.Abs(_energy[0] - _energy[1]) > 0.01f) return _energy[0] > _energy[1] ? 0 : 1;
            return -1;
        }

        protected override string TwoPlayerResult()
        {
            int winner = Winner();
            string how = _knockOut >= 0 ? "K.O." : $"runde {_boutsWon[0]}:{_boutsWon[1]}";
            return (winner < 0 ? $"NERIJEŠENO ({how})" : $"{NameOf(winner)} POBJEĐUJE ({how})") +
                $"|{NameOf(0)}: {PlayerScores[0]} bodova · pogodaka {_hits[0]}, blokova {_blocks[0]}, izmaka {_dodges[0]}\n{MatchStats(0)}" +
                $"\n{NameOf(1)}: {PlayerScores[1]} bodova · pogodaka {_hits[1]}, blokova {_blocks[1]}, izmaka {_dodges[1]}\n{MatchStats(1)}";
        }

        // ---------- The simulated boxers: they take turns; the other guards, slips, or takes the punch ----------

        public void Drive(PoseSimulator[] simulators)
        {
            if (!Versus)
            {
                BotDriver.Drive(simulators[0], BotHand, BotStep(), BotLift());
                return;
            }
            // Every 1.2 s the other player attacks; the defender guards, slips or stands, in turn.
            int turn = Mathf.FloorToInt(PlayTime / 1.2f);
            float inTurn = PlayTime - turn * 1.2f;
            int attacker = turn % 2, reaction = (turn / 2) % 3;
            for (int p = 0; p < simulators.Length && p < 2; p++)
            {
                var body = BodyOf(p);
                float home = BoxerSide(p) * 0.75f;
                if (p == attacker)
                {
                    // Guard, then a straight right (or left) to the head, then back.
                    int hand = (turn / 2) % 2;
                    bool punching = inTurn > 0.6f && inTurn < 0.9f;
                    Vector3? Hand(int side)
                    {
                        var target = new Vector3(body.Head.x + (side == 0 ? -0.12f : 0.12f), body.Head.y - 0.1f, punching && side == hand ? -1f : 0f);
                        return target;
                    }
                    BotDriver.Drive(simulators[p], Hand, home, 0f);
                }
                else if (reaction == 0)
                    BotDriver.Drive(simulators[p], side => new Vector3(body.Head.x + (side == 0 ? -0.1f : 0.1f), body.Head.y - 0.02f, 0f), home, 0f);
                else if (reaction == 1)
                    BotDriver.Drive(simulators[p], side => null, inTurn > 0.3f && inTurn < 1.1f ? home + BoxerSide(p) * 0.35f : home, 0f);
                else
                    BotDriver.Drive(simulators[p], side => null, home, 0f);
            }
        }

        bool VersusPassed(out string summary)
        {
            summary = $"match: P1 {PlayerScores[0]} pts (hits {_hits[0]}/{_thrown[0]}, blocks {_blocks[0]}, dodges {_dodges[0]}, energy {_energy[0]:0.00}), " +
                $"P2 {PlayerScores[1]} pts (hits {_hits[1]}/{_thrown[1]}, blocks {_blocks[1]}, dodges {_dodges[1]}, energy {_energy[1]:0.00}), winner {Winner() + 1}, K.O. {_knockOut + 1}";
            summary += $", rounds {_boutsWon[0]}:{_boutsWon[1]}, round reached {_bout + 1}";
            return _hits[0] + _hits[1] > 2 && _blocks[0] + _blocks[1] > 0 && _dodges[0] + _dodges[1] > 0;
        }
    }
}
