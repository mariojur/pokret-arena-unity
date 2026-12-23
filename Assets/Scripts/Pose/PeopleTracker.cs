using System;
using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// Turns the people that the pose tracking finds in each picture (0, 1 or 2, in any order) into two steady players.
    /// <list type="bullet">
    /// <item>Identity: each person keeps their slot from picture to picture by where their hips are, also while two
    /// people cross and one of them is hidden for a moment. A lost person keeps the slot for a while.</item>
    /// <item>Order: player 1 is the one on the left (as the players see it, facing the TV). When the two have changed
    /// sides for a while, the slots are exchanged, but only while <see cref="AllowReorder"/> is on (not during a round).</item>
    /// <item>Smoothing: a One Euro filter per joint, strong while still and light while moving fast.</item>
    /// <item>Outliers: the arm and leg bones are measured against the torso for each person (calibration); a joint that
    /// makes its bone much longer than measured is held where it was for that picture.</item>
    /// <item>Players entering and leaving are noticed and written to the log.</item>
    /// </list>
    /// Pure logic without Unity objects, so it works the same with the camera, Apple's tracking and the test player.
    /// </summary>
    public sealed class PeopleTracker
    {
        public const int Slots = 2, Joints = PoseTracker.LandmarkCount;
        /// <summary>A person not seen keeps their slot this long (seconds) before counting as gone.</summary>
        public const float HoldSeconds = 1.5f;
        /// <summary>During a round (no reordering) someone not seen is held longer: in Mario's log of 22.12. the second
        /// player "came in" and "left" every few seconds while playing.</summary>
        public const float RoundHoldSeconds = 3f;
        float Hold => AllowReorder ? HoldSeconds : RoundHoldSeconds;
        /// <summary>Hips further outside the picture than this (share of its width) belong to a person MediaPipe only guesses at.</summary>
        const float OutsideMargin = 0.08f;
        float _outsideLogged = -9f;
        /// <summary>How far the hips may move between two pictures and still be the same person, in picture heights.</summary>
        const float MatchRadius = 0.25f;
        /// <summary>The two must stand the other way round by this much, for this long, before the slots are exchanged.</summary>
        const float ReorderMargin = 0.05f, ReorderSeconds = 1.2f;
        /// <summary>Player 1 gone and player 2 still playing this long: player 2 becomes player 1.</summary>
        const float PromoteSeconds = 0.6f;
        /// <summary>Good pictures used to measure the bones, and how much longer than measured a bone may get.</summary>
        const int CalibrationFrames = 24;
        const float BoneSlack = 1.45f, BoneSlackAdd = 0.08f;
        /// <summary>One Euro settings: picture (shares of the picture) and body (metres).</summary>
        const float PictureCutoff = 2f, PictureBeta = 5f, BodyCutoff = 2f, BodyBeta = 1.5f;

        /// <summary>Upper arm, forearm, thigh, shin on each side: the joint nearer the body first.</summary>
        static readonly (int from, int to)[] Bones = { (11, 13), (13, 15), (12, 14), (14, 16), (23, 25), (25, 27), (24, 26), (26, 28) };
        /// <summary>
        /// The smallest measure each bone gets, a little under a grown-up's (bone over torso): a limb pointing at the
        /// camera while measuring looks short and must not make the check too strict.
        /// </summary>
        static readonly float[] Floor = { 0.54f, 0.47f, 0.54f, 0.47f, 0.76f, 0.72f, 0.76f, 0.72f };
        /// <summary>The joints that move with a joint at a bone's end (the hand with the wrist, the foot with the ankle).</summary>
        static readonly Dictionary<int, int[]> Carried = new Dictionary<int, int[]>
        {
            [13] = new[] { 15, 17, 19, 21 }, [14] = new[] { 16, 18, 20, 22 }, [15] = new[] { 17, 19, 21 }, [16] = new[] { 18, 20, 22 },
            [25] = new[] { 27, 29, 31 }, [26] = new[] { 28, 30, 32 }, [27] = new[] { 29, 31 }, [28] = new[] { 30, 32 },
        };

        public sealed class Person
        {
            public readonly int slot;
            /// <summary>Same forms as <see cref="PoseTracker.Body"/>, <see cref="PoseTracker.Picture"/> and <see cref="PoseTracker.Visibility"/>, smoothed.</summary>
            public readonly Vector3[] Body = new Vector3[Joints];
            public readonly Vector2[] Picture = new Vector2[Joints];
            public readonly float[] Visibility = new float[Joints];
            /// <summary>Seen in the newest picture.</summary>
            public bool Present { get; internal set; }
            /// <summary>Seen now or lately: the slot belongs to someone.</summary>
            public bool Active { get; internal set; }
            public float LastSeen { get; internal set; } = -99f;
            /// <summary>Middle of the hips in the picture.</summary>
            public Vector2 Hips { get; internal set; }
            /// <summary>How fast the hips move across the picture (shares per second), to follow a person hidden for a moment.</summary>
            public Vector2 Velocity { get; internal set; }
            /// <summary>Where the hips are expected now: a hidden person keeps going the way they went, for half a second.</summary>
            public Vector2 Predicted(float time) => Hips + Velocity * Mathf.Clamp(time - LastSeen, 0f, 0.5f);
            /// <summary>The bones have been measured.</summary>
            public bool Calibrated => _calibrated;
            /// <summary>Joints held because their bone got too long, since the person came.</summary>
            public int Rejected { get; internal set; }
            /// <summary>Measured bone length over torso length, per bone in <see cref="Bones"/>.</summary>
            public float[] BoneRatios => _reference;

            internal readonly OneEuroFilter[] pictureFilter = new OneEuroFilter[Joints], bodyFilter = new OneEuroFilter[Joints];
            internal readonly float[] _reference = new float[Bones.Length];
            internal readonly List<float>[] _samples = new List<float>[Bones.Length];
            internal readonly int[] _rejectedInRow = new int[Joints];
            internal bool _calibrated;
            internal float _lastTime = -1f;

            internal Person(int slot)
            {
                this.slot = slot;
                for (int i = 0; i < _samples.Length; i++) _samples[i] = new List<float>();
            }

            internal void Restart()
            {
                for (int i = 0; i < Joints; i++)
                {
                    pictureFilter[i] = default;
                    bodyFilter[i] = default;
                    _rejectedInRow[i] = 0;
                }
                _lastTime = -1f;
                Rejected = 0;
                Velocity = Vector2.zero;
                Recalibrate();
            }

            internal void Recalibrate()
            {
                _calibrated = false;
                foreach (var list in _samples) list.Clear();
            }

            internal void CopyFrom(Person other)
            {
                Array.Copy(other.Body, Body, Joints);
                Array.Copy(other.Picture, Picture, Joints);
                Array.Copy(other.Visibility, Visibility, Joints);
                Array.Copy(other.pictureFilter, pictureFilter, Joints);
                Array.Copy(other.bodyFilter, bodyFilter, Joints);
                Array.Copy(other._reference, _reference, _reference.Length);
                Array.Copy(other._rejectedInRow, _rejectedInRow, Joints);
                for (int i = 0; i < _samples.Length; i++)
                {
                    _samples[i].Clear();
                    _samples[i].AddRange(other._samples[i]);
                }
                _calibrated = other._calibrated;
                _lastTime = other._lastTime;
                Present = other.Present;
                Active = other.Active;
                LastSeen = other.LastSeen;
                Hips = other.Hips;
                Velocity = other.Velocity;
                Rejected = other.Rejected;
            }
        }

        public readonly Person[] People = { new Person(0), new Person(1) };
        /// <summary>The people found in the newest picture, before they are matched to slots; filled by the caller.</summary>
        public readonly Vector3[][] InBody = { new Vector3[Joints], new Vector3[Joints] };
        public readonly Vector2[][] InPicture = { new Vector2[Joints], new Vector2[Joints] };
        public readonly float[][] InVisibility = { new float[Joints], new float[Joints] };

        /// <summary>Exchanging slots by left and right, and moving player 2 up when player 1 left. Off during a round.</summary>
        public bool AllowReorder { get; set; } = true;
        /// <summary>Width over height of the picture, so distances are the same across and up.</summary>
        public float Aspect { get; set; } = 1.333f;
        /// <summary>Times the two slots were exchanged (left and right, or player 2 moving up).</summary>
        public int Reorders { get; private set; }
        /// <summary>A person came into a slot (true) or left it (false).</summary>
        public event Action<int, bool> Changed;

        readonly Person _spare = new Person(-1);
        readonly int[] _slotOf = new int[Slots];
        float _wrongOrderFor, _promoteFor, _lastProcess = -1f;

        /// <summary>Matches the <paramref name="count"/> people in <see cref="InBody"/>, <see cref="InPicture"/>, <see cref="InVisibility"/> to the slots.</summary>
        public void Process(int count, float time)
        {
            count = Mathf.Clamp(count, 0, Slots);
            count = DropOutside(count, time);
            float step = _lastProcess < 0f ? 0f : Mathf.Clamp(time - _lastProcess, 0f, 0.5f);
            _lastProcess = time;
            Match(count, time);

            for (int s = 0; s < Slots; s++)
            {
                var person = People[s];
                int from = Array.IndexOf(_slotOf, s);
                bool wasActive = person.Active;
                if (from >= 0 && from < count)
                {
                    if (!person.Active)
                    {
                        person.Restart();
                        FileLog.Write($"[People] Player {s + 1} came in (hips at {HipsOf(from).x:0.00} of the picture width)");
                    }
                    Take(person, from, time);
                    person.Present = true;
                    person.Active = true;
                    person.LastSeen = time;
                }
                else
                {
                    person.Present = false;
                    person.Active = time - person.LastSeen < Hold;
                    if (wasActive && !person.Active)
                        FileLog.Write($"[People] Player {s + 1} left (not seen for {Hold:0.0} s; {person.Rejected} joints held as outliers)");
                }
                if (wasActive != person.Active) Changed?.Invoke(s, person.Active);
            }
            Doubt(step, time);
            if (AllowReorder) Reorder(step, time);
            else _wrongOrderFor = _promoteFor = 0f;
        }

        /// <summary>
        /// MediaPipe also reports people it sees only in part, guessing hips far outside the picture (Mario's log: hips at
        /// 1.45 or below 0 of the picture width). Those are not players: they are left out, logged at most once a second.
        /// </summary>
        int DropOutside(int count, float time)
        {
            for (int c = count - 1; c >= 0; c--)
            {
                Vector2 hips = HipsOf(c);
                if (hips.x > -OutsideMargin && hips.x < 1f + OutsideMargin && hips.y > -OutsideMargin && hips.y < 1f + OutsideMargin) continue;
                if (time - _outsideLogged > 1f)
                {
                    _outsideLogged = time;
                    FileLog.Write($"[People] A pose left out: hips at {hips.x:0.00}, {hips.y:0.00} of the picture, outside it");
                }
                count--;
                if (c == count) continue;
                (InBody[c], InBody[count]) = (InBody[count], InBody[c]);
                (InPicture[c], InPicture[count]) = (InPicture[count], InPicture[c]);
                (InVisibility[c], InVisibility[count]) = (InVisibility[count], InVisibility[c]);
            }
            return count;
        }

        /// <summary>Hips this close (in picture heights) could be either person; this far apart again they are two for sure.</summary>
        const float DoubtNear = 0.1f, DoubtHidden = 0.2f, DoubtClear = 0.17f, ClearSeconds = 0.35f;
        float _clearFor;
        /// <summary>
        /// The two are over each other, or one is hidden by the other, so who is who is a guess. The games stop taking
        /// moves and show a "?" until the two stand apart again, instead of silently exchanging the players.
        /// </summary>
        public bool Ambiguous { get; private set; }

        void Doubt(float step, float time)
        {
            Person a = People[0], b = People[1];
            bool both = a.Active && b.Active;
            float gap = both ? Distance(a.Predicted(time), b.Predicted(time)) : 9f;
            bool hidden = both && a.Present != b.Present && Distance(a.Hips, b.Hips) < DoubtHidden;
            if (!Ambiguous)
            {
                if (!both || (gap > DoubtNear && !hidden)) return;
                Ambiguous = true;
                _clearFor = 0f;
                FileLog.Write($"[People] Who is who is not sure (hips {gap:0.00} apart{(hidden ? ", one hidden" : "")}): moves are not taken");
                return;
            }
            _clearFor = !both || (gap > DoubtClear && !hidden) ? _clearFor + step : 0f;
            if (_clearFor < ClearSeconds) return;
            Ambiguous = false;
            FileLog.Write($"[People] The players are apart again (player 1 at {a.Hips.x:0.00}, player 2 at {b.Hips.x:0.00})");
        }

        Vector2 HipsOf(int candidate)
        {
            var p = InPicture[candidate];
            var v = InVisibility[candidate];
            // Hips, or below the shoulders when the hips are not seen.
            if (Mathf.Min(v[23], v[24]) > 0.3f) return (p[23] + p[24]) * 0.5f;
            return (p[11] + p[12]) * 0.5f + new Vector2(0f, 0.15f);
        }

        float Distance(Vector2 a, Vector2 b) => new Vector2((a.x - b.x) * Aspect, a.y - b.y).magnitude;

        /// <summary>Fills <see cref="_slotOf"/>: which slot each found person goes to.</summary>
        void Match(int count, float time)
        {
            for (int i = 0; i < Slots; i++) _slotOf[i] = -1;
            if (count == 0) return;
            // Slots that still belong to someone, with how far each found person is from them.
            float Radius(Person p) => MatchRadius + Mathf.Clamp(time - p.LastSeen, 0f, Hold) * 0.4f;
            bool a = People[0].Active, b = People[1].Active;
            if (count == 2 && a && b)
            {
                Vector2 h0 = HipsOf(0), h1 = HipsOf(1);
                Vector2 s0 = People[0].Predicted(time), s1 = People[1].Predicted(time);
                float straight = Distance(h0, s0) + Distance(h1, s1);
                float crossed = Distance(h0, s1) + Distance(h1, s0);
                _slotOf[0] = straight <= crossed ? 0 : 1;
                _slotOf[1] = 1 - _slotOf[0];
                return;
            }
            // Nearest pairs first, each within reach of the slot's last place.
            var pairs = new List<(float d, int c, int s)>();
            for (int c = 0; c < count; c++)
                for (int s = 0; s < Slots; s++)
                    if (People[s].Active) pairs.Add((Distance(HipsOf(c), People[s].Predicted(time)), c, s));
            pairs.Sort((x, y) => x.d.CompareTo(y.d));
            bool[] slotTaken = new bool[Slots];
            foreach (var (d, c, s) in pairs)
            {
                if (_slotOf[c] >= 0 || slotTaken[s] || d > Radius(People[s])) continue;
                _slotOf[c] = s;
                slotTaken[s] = true;
            }
            // New people: into free slots, the one more on the left (larger picture x: the camera sees a mirror) first.
            var unplaced = new List<int>();
            for (int c = 0; c < count; c++) if (_slotOf[c] < 0) unplaced.Add(c);
            unplaced.Sort((x, y) => HipsOf(y).x.CompareTo(HipsOf(x).x));
            foreach (int c in unplaced)
            {
                int free = -1;
                for (int s = 0; s < Slots && free < 0; s++) if (!slotTaken[s] && !People[s].Active) free = s;
                // No free slot: the slot of someone lost the longest (they moved far while unseen).
                if (free < 0)
                    for (int s = 0; s < Slots; s++)
                        if (!slotTaken[s] && !People[s].Present && (free < 0 || People[s].LastSeen < People[free].LastSeen)) free = s;
                if (free < 0) continue;
                _slotOf[c] = free;
                slotTaken[free] = true;
            }
        }

        /// <summary>Copies one found person into a slot, with the bone check and the smoothing.</summary>
        void Take(Person person, int candidate, float time)
        {
            var body = InBody[candidate];
            var picture = InPicture[candidate];
            var seen = InVisibility[candidate];
            float dt = person._lastTime < 0f ? 0f : Mathf.Clamp(time - person._lastTime, 0.001f, 0.25f);
            person._lastTime = time;
            Vector2 hips = HipsOf(candidate);
            float since = time - person.LastSeen;
            if (person.Present && since > 0.001f && since < 0.3f)
                person.Velocity = Vector2.Lerp(person.Velocity, (hips - person.Hips) / since, 0.3f);
            else if (!person.Present) person.Velocity = Vector2.zero;
            person.Hips = hips;

            bool[] hold = HeldJoints(person, picture, seen);
            for (int i = 0; i < Joints; i++)
            {
                if (hold[i] && dt > 0f)
                {
                    // The joint stays where it was; it counts as barely seen.
                    person.Visibility[i] = Mathf.Min(seen[i], 0.3f);
                    continue;
                }
                Vector3 p = person.pictureFilter[i].Filter(new Vector3(picture[i].x * Aspect, picture[i].y, 0f), dt, PictureCutoff, PictureBeta);
                person.Picture[i] = new Vector2(p.x / Aspect, p.y);
                person.Body[i] = person.bodyFilter[i].Filter(body[i], dt, BodyCutoff, BodyBeta);
                person.Visibility[i] = seen[i];
            }
        }

        /// <summary>Measures the bones while the person is clearly seen, then marks joints that stretch a bone too far.</summary>
        bool[] HeldJoints(Person person, Vector2[] picture, float[] seen)
        {
            var hold = new bool[Joints];
            Vector2 Point(int i) => new Vector2(picture[i].x * Aspect, picture[i].y);
            float torso = Vector2.Distance((Point(11) + Point(12)) * 0.5f, (Point(23) + Point(24)) * 0.5f);
            bool torsoSeen = Mathf.Min(Mathf.Min(seen[11], seen[12]), Mathf.Min(seen[23], seen[24])) > 0.6f;
            if (!torsoSeen || torso < 0.03f) return hold;

            if (!person._calibrated)
            {
                bool allSeen = true;
                foreach (var (from, to) in Bones) allSeen &= seen[from] > 0.7f && seen[to] > 0.7f;
                if (!allSeen) return hold;
                for (int b = 0; b < Bones.Length; b++)
                    person._samples[b].Add(Vector2.Distance(Point(Bones[b].from), Point(Bones[b].to)) / torso);
                if (person._samples[0].Count < CalibrationFrames) return hold;
                for (int b = 0; b < Bones.Length; b++)
                {
                    // A high share and not the longest: a limb pointing at the camera looks short, a glitch looks long.
                    var list = person._samples[b];
                    list.Sort();
                    person._reference[b] = Mathf.Max(Floor[b], list[Mathf.Clamp(Mathf.RoundToInt(list.Count * 0.8f), 0, list.Count - 1)]);
                }
                person._calibrated = true;
                FileLog.Write($"[People] Player {person.slot + 1} bones measured (over the torso): arms {person._reference[0]:0.00}/{person._reference[1]:0.00} {person._reference[2]:0.00}/{person._reference[3]:0.00}, legs {person._reference[4]:0.00}/{person._reference[5]:0.00} {person._reference[6]:0.00}/{person._reference[7]:0.00}");
                return hold;
            }

            for (int b = 0; b < Bones.Length; b++)
            {
                var (from, to) = Bones[b];
                if (seen[from] < 0.3f || seen[to] < 0.3f) continue;
                float ratio = Vector2.Distance(Point(from), Point(to)) / torso;
                float reference = person._reference[b];
                if (ratio > reference * BoneSlack + BoneSlackAdd && person._rejectedInRow[to] < 12)
                {
                    // Held for a few pictures at most: if it stays long, it is real (or the measure was wrong).
                    person._rejectedInRow[to]++;
                    person.Rejected++;
                    hold[to] = true;
                    if (Carried.TryGetValue(to, out var carried)) foreach (int c in carried) hold[c] = true;
                }
                else
                {
                    person._rejectedInRow[to] = 0;
                    // A bone seen a little longer than measured: the measure grows slowly.
                    if (ratio > reference && ratio < reference * BoneSlack) person._reference[b] = Mathf.Lerp(reference, ratio, 0.02f);
                }
            }
            return hold;
        }

        /// <summary>Player 1 is on the left; player 2 moves up when player 1 has gone.</summary>
        void Reorder(float step, float time)
        {
            Person first = People[0], second = People[1];
            if (first.Present && second.Present && first.Hips.x < second.Hips.x - ReorderMargin)
            {
                _wrongOrderFor += step;
                if (_wrongOrderFor >= ReorderSeconds)
                {
                    Exchange("player 1 is now the one on the left");
                    _wrongOrderFor = 0f;
                }
            }
            else _wrongOrderFor = 0f;

            if (!first.Active && second.Present)
            {
                _promoteFor += step;
                if (_promoteFor >= PromoteSeconds)
                {
                    Exchange("player 1 left, so player 2 is now player 1");
                    _promoteFor = 0f;
                    Changed?.Invoke(0, true);
                    Changed?.Invoke(1, false);
                }
            }
            else _promoteFor = 0f;
        }

        void Exchange(string why)
        {
            _spare.CopyFrom(People[0]);
            People[0].CopyFrom(People[1]);
            People[1].CopyFrom(_spare);
            Reorders++;
            FileLog.Write($"[People] Slots exchanged: {why}");
        }

        /// <summary>
        /// At the start of a round: if both are seen and player 1 is clearly on the right, exchange them now
        /// instead of waiting for the slow reorder. Returns true when they were exchanged.
        /// </summary>
        public bool PutInOrder()
        {
            Person first = People[0], second = People[1];
            _wrongOrderFor = 0f;
            if (!first.Present || !second.Present || first.Hips.x >= second.Hips.x - ReorderMargin) return false;
            Exchange("player 1 is the one on the left when the round starts");
            return true;
        }

        /// <summary>Exchanges the two found people before matching, as MediaPipe may list them either way.</summary>
        public void SwapCandidates()
        {
            for (int i = 0; i < Joints; i++)
            {
                (InBody[0][i], InBody[1][i]) = (InBody[1][i], InBody[0][i]);
                (InPicture[0][i], InPicture[1][i]) = (InPicture[1][i], InPicture[0][i]);
                (InVisibility[0][i], InVisibility[1][i]) = (InVisibility[1][i], InVisibility[0][i]);
            }
        }

        /// <summary>Measures the bones of everyone again (the calibration screen).</summary>
        public void Recalibrate()
        {
            foreach (var person in People) person.Recalibrate();
            FileLog.Write("[People] Measuring the bones again");
        }

        /// <summary>Everyone counts as gone at once (a new camera or tracking).</summary>
        public void Clear()
        {
            foreach (var person in People)
            {
                person.Present = person.Active = false;
                person.LastSeen = -99f;
            }
        }
    }
}
