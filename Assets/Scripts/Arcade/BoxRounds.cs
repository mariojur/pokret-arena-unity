using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Boks in three rounds, for one player and for two: the time is cut into three rounds with a bell, a short
    /// break between them and a moment at the end for the winner. Each round has a winner; the most rounds win the
    /// match (a knock-out wins at once in a match for two).
    /// Alone, the sparring partner boxes in a different style each round: a technician (pads on the beat), an attacker
    /// (pads on every beat and punches to duck) and a defender (quick one-two pairs, walls to step around).
    /// Also counted here: combinations (hits with alternating hands, one after the other), punch speed and accuracy.
    /// </summary>
    public sealed partial class BoxGame
    {
        const int Bouts = 3;
        const float BreakSeconds = 2f, FinaleSeconds = 2.5f, ChainGap = 0.9f;

        enum Style { Technician, Attacker, Defender }
        static readonly string[] StyleNames = { "TEHNIČAR", "NAPADAČ", "BRANIČ" };
        static readonly string[] StyleHints = { "udaraj na ritam", "brže! sagni se pod njegove udarce", "kombinacije 1-2, izbjegni zid" };

        float _boutLength = 20f;
        int _bout;
        bool _boutOver, _finale;
        readonly int[] _boutsWon = new int[2], _boutStartPoints = new int[2];
        // Alone: damage given and taken in this round; knock-outs of the partner.
        float _boutGiven, _boutTaken;
        int _knockDowns;
        float _fallAt = -9f, _celebrateAt = -9f;
        // Combinations, speed and accuracy per player.
        readonly int[] _chain = new int[2], _bestChain = new int[2], _lastSide = { -1, -1 }, _speedCount = new int[2];
        readonly float[] _lastHitAt = { -9f, -9f }, _speedSum = new float[2], _fastest = new float[2];

        Style CurrentStyle => (Style)Mathf.Clamp(_bout, 0, 2);
        /// <summary>Between rounds (and in the moment at the end) nothing is thrown and no punch counts.</summary>
        bool Resting => _finale || (_bout > 0 && PlayTime - _bout * _boutLength < BreakSeconds);
        public int BoutsWon(int player) => _boutsWon[player];

        void StartBouts()
        {
            // The last few seconds are for the winner; the rest is three equal rounds.
            _boutLength = Mathf.Max(5f, (TimeLeft - FinaleSeconds) / Bouts);
            _bout = 0;
            _boutOver = _finale = false;
            _boutGiven = _boutTaken = 0f;
            _knockDowns = 0;
            _fallAt = _celebrateAt = -9f;
            for (int p = 0; p < 2; p++)
            {
                _boutsWon[p] = _boutStartPoints[p] = 0;
                _chain[p] = _bestChain[p] = _speedCount[p] = 0;
                _lastSide[p] = -1;
                _lastHitAt[p] = -9f;
                _speedSum[p] = _fastest[p] = 0f;
            }
            BeginBout();
        }

        /// <summary>Moves to the next round when its time comes; at the end, the moment for the winner.</summary>
        void UpdateBouts()
        {
            if (_finale) return;
            if (PlayTime >= _boutLength * Bouts)
            {
                EndBout();
                _finale = true;
                Finale();
                return;
            }
            int bout = Mathf.Min(Bouts - 1, (int)(PlayTime / _boutLength));
            if (bout == _bout) return;
            EndBout();
            _bout = bout;
            BeginBout();
        }

        void BeginBout()
        {
            _boutOver = false;
            _boutGiven = _boutTaken = 0f;
            for (int p = 0; p < 2; p++) _boutStartPoints[p] = PlayerScores[p];
            string title = Versus ? $"RUNDA {_bout + 1}" : $"RUNDA {_bout + 1} · {StyleNames[_bout]}";
            if (_roundText != null) _roundText.text = Versus ? $"RUNDA {_bout + 1}/{Bouts}" : $"{_bout + 1}/{Bouts} {StyleNames[_bout]}";
            ShowBanner(Versus ? title : $"{title}\n<size=40>{StyleHints[_bout]}</size>", Look.Orange, 1.6f);
            ArcadeSfx.Play(ArcadeSfx.Bell, 0.8f);
            ArcadeSfx.Play(ArcadeSfx.Sting, 0.5f);
            if (!Versus)
            {
                // A fresh round: both get their breath back.
                _partnerEnergy = 1f;
                _playerEnergy = 1f;
            }
            FileLog.Write($"[Box] Round {_bout + 1} of {Bouts}{(Versus ? "" : $", partner style {CurrentStyle}")}");
        }

        /// <summary>Decides the round that just ended.</summary>
        void EndBout()
        {
            if (_boutOver) return;
            _boutOver = true;
            int winner;
            string line;
            if (Versus)
            {
                int a = PlayerScores[0] - _boutStartPoints[0], b = PlayerScores[1] - _boutStartPoints[1];
                winner = a > b ? 0 : b > a ? 1 : -1;
                line = winner < 0 ? $"RUNDA {_bout + 1}: NERIJEŠENO" : $"RUNDA {_bout + 1}: IGRAČ {winner + 1}";
                FileLog.Write($"[Box] Round {_bout + 1}: points P1 {a}, P2 {b}, winner {(winner < 0 ? "none" : $"P{winner + 1}")}");
            }
            else
            {
                // Alone: the round goes to whoever lost less breath; a knock-out of the partner counts as a whole bar.
                winner = _boutGiven > _boutTaken + 0.001f ? 0 : _boutTaken > _boutGiven + 0.001f ? 1 : -1;
                line = winner == 0 ? $"RUNDA {_bout + 1} JE TVOJA!" : winner == 1 ? $"RUNDU {_bout + 1} DOBIVA SJENA" : $"RUNDA {_bout + 1}: NERIJEŠENO";
                FileLog.Write($"[Box] Round {_bout + 1} ({CurrentStyle}): given {_boutGiven:0.00}, taken {_boutTaken:0.00}, winner {(winner == 0 ? "player" : winner == 1 ? "partner" : "none")}");
            }
            if (winner >= 0) _boutsWon[winner]++;
            ArcadeSfx.Play(ArcadeSfx.Bells, 0.75f);
            if (winner == 0 || Versus) ArcadeSfx.Play(ArcadeSfx.Cheer, 0.5f);
            if (_bout < Bouts - 1) ShowBanner(line, winner == 0 ? Look.Green : Versus && winner == 1 ? Look.Coral : Look.Orange, 1.4f);
        }

        /// <summary>The end: who won, shown in the ring for a moment before the results.</summary>
        void Finale()
        {
            int winner = MatchWinner();
            if (Versus)
            {
                ShowBanner(winner < 0 ? "NERIJEŠENO!" : $"POBJEDNIK: IGRAČ {winner + 1}!", winner < 0 ? Look.Orange : PlayersView.Colors[winner], FinaleSeconds);
                if (winner >= 0)
                {
                    Vector3 at = new Vector3(BoxerSide(winner) * BoxerX, 2.2f, RingZ);
                    Burst(at, PlayersView.Colors[winner], 60, 4f, 0.08f);
                    Burst(at, Look.Yellow, 40, 3f, 0.07f);
                    Flash(1 - winner, new Color(0.2f, 0.2f, 0.25f, 0.7f));
                    _tintUntil[1 - winner] = Time.time + FinaleSeconds;
                }
            }
            else
            {
                if (winner == 0) _fallAt = Time.time;
                else _celebrateAt = Time.time;
                ShowBanner(winner == 0 ? "POBJEDA!" : winner == 1 ? "SJENA JE BOLJA" : "NERIJEŠENO!", winner == 0 ? Look.Green : Look.Orange, FinaleSeconds);
                if (winner == 0) Burst(new Vector3(_partnerX, 2f, PartnerZ - 0.5f), Look.Yellow, 60, 4f, 0.08f);
            }
            ArcadeSfx.Play(ArcadeSfx.Cheer, 0.9f);
            ArcadeSfx.Play(ArcadeSfx.Sting, 0.6f);
        }

        /// <summary>0 or 1, or -1 for a draw: a knock-out, then rounds, then points.</summary>
        int MatchWinner()
        {
            if (Versus && _knockOut >= 0) return _knockOut;
            if (_boutsWon[0] != _boutsWon[1]) return _boutsWon[0] > _boutsWon[1] ? 0 : 1;
            if (Versus && PlayerScores[0] != PlayerScores[1]) return PlayerScores[0] > PlayerScores[1] ? 0 : 1;
            return -1;
        }

        /// <summary>A landed punch: the chain of alternating hands, its call and bonus, and the punch speed.</summary>
        int Landed(int player, int side, float speed, Vector3 at, Color color)
        {
            bool chained = _lastSide[player] >= 0 && _lastSide[player] != side && Time.time - _lastHitAt[player] < ChainGap;
            _chain[player] = chained ? _chain[player] + 1 : 1;
            _lastSide[player] = side;
            _lastHitAt[player] = Time.time;
            _bestChain[player] = Mathf.Max(_bestChain[player], _chain[player]);
            _speedSum[player] += speed;
            _speedCount[player]++;
            _fastest[player] = Mathf.Max(_fastest[player], speed);
            int bonus = 0;
            if (_chain[player] >= 2)
            {
                bonus = 5 * _chain[player];
                string call = _chain[player] == 2 ? "1-2!" : _chain[player] == 3 ? "1-2-3!" : $"KOMBINACIJA x{_chain[player]}!";
                Popup(call, at + Vector3.up * 0.45f, color, _chain[player] >= 4 ? 80 : 64, 0.9f);
                if (_chain[player] >= 3) ArcadeSfx.Play(ArcadeSfx.Cheer, 0.35f + 0.05f * _chain[player]);
            }
            if (speed > 3f)
            {
                bonus += 5;
                Popup("BRZO!", at + Vector3.down * 0.3f, Look.Yellow, 44, 0.6f);
            }
            if (bonus > 0) AddPoints(player, bonus);
            return bonus;
        }

        float AverageSpeed(int player) => _speedCount[player] > 0 ? _speedSum[player] / _speedCount[player] : 0f;

        /// <summary>The sparring partner falls down (knocked out) or bounces happily (won), then carries on.</summary>
        void AnimatePartner()
        {
            if (_partner == null) return;
            float fall = Time.time - _fallAt, party = Time.time - _celebrateAt;
            if (fall < 1.8f)
            {
                // Tips over backwards, lies a moment, gets up.
                float k = fall < 0.35f ? fall / 0.35f : fall < 1.3f ? 1f : 1f - (fall - 1.3f) / 0.5f;
                _partner.localRotation = Quaternion.Euler(-70f * Mathf.SmoothStep(0f, 1f, k), 0f, 0f);
            }
            else if (party < FinaleSeconds + 1f)
            {
                _partner.localRotation = Quaternion.Euler(0f, Mathf.Sin(party * 9f) * 20f, 0f);
                _partner.localPosition += Vector3.up * Mathf.Abs(Mathf.Sin(party * 9f)) * 0.18f;
            }
            else _partner.localRotation = Quaternion.identity;
        }

        string MatchStats(int player)
        {
            int landed = Versus ? _hits[player] : Punched, tries = Versus ? _thrown[player] : Pads;
            int accuracy = tries > 0 ? Mathf.RoundToInt(100f * landed / tries) : 0;
            return $"preciznost {accuracy}% · brzina {AverageSpeed(player):0.0} m/s (najbrži {_fastest[player]:0.0}) · kombinacija x{_bestChain[player]}";
        }

        protected override string ResultText(bool record, int best)
        {
            int winner = MatchWinner();
            string top = winner == 0 ? $"POBJEDA {_boutsWon[0]}:{_boutsWon[1]}" : winner == 1 ? $"PORAZ {_boutsWon[0]}:{_boutsWon[1]}" : $"NERIJEŠENO {_boutsWon[0]}:{_boutsWon[1]}";
            string bottom = $"Bodovi {Score} · {(record ? "NOVI REKORD!" : $"rekord {best}")}\n{MatchStats(0)}";
            if (_knockDowns > 0) bottom += $" · nokauta {_knockDowns}";
            return top + "|" + bottom;
        }
    }
}
