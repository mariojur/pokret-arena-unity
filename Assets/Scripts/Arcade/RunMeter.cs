using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Running on the spot, measured from the body: a step is a knee that lifts towards the hip, the two knees
    /// taking turns. When the legs are not seen well (a phone close to the floor, long trousers), arm pumping
    /// counts too: a hand that swings up past the chest and back. Gives the steps per second and a running speed.
    /// </summary>
    public sealed class RunMeter
    {
        /// <summary>Knee height over the hip, in metres, above which a knee counts as lifted, and below which it is down again.</summary>
        const float KneeUp = -0.34f, KneeDown = -0.4f;
        /// <summary>Metres per second of running speed for each step per second.</summary>
        const float MetresPerStep = 1.65f, MaxSpeed = 11f;

        readonly Queue<float> _steps = new Queue<float>();
        readonly bool[] _kneeUp = new bool[2], _handUp = new bool[2];
        int _lastSide = -1;
        float _lastKneeStep = -9f, _time;

        public int Steps { get; private set; }
        /// <summary>Steps per second over the last second and a bit.</summary>
        public float Cadence { get; private set; }
        /// <summary>The running speed it gives, in metres per second; it rises and falls smoothly.</summary>
        public float Speed { get; private set; }
        /// <summary>True for one frame when a step was taken.</summary>
        public bool Stepped { get; private set; }

        public void Reset()
        {
            _steps.Clear();
            Steps = 0;
            Cadence = Speed = 0f;
            _lastSide = -1;
            _kneeUp[0] = _kneeUp[1] = _handUp[0] = _handUp[1] = false;
        }

        public void Update(BodySpace body, float dt, float pace = 1f)
        {
            _time += dt;
            Stepped = false;
            if (body != null && body.Visible)
            {
                Vector3 hips = body.Hips;
                for (int side = 0; side < 2; side++)
                {
                    float knee = body.Joint(side == 0 ? BodySpace.LeftKnee : BodySpace.RightKnee).y - hips.y;
                    if (!_kneeUp[side] && knee > KneeUp)
                    {
                        _kneeUp[side] = true;
                        if (_lastSide != side) { Step(side); _lastKneeStep = _time; }
                    }
                    else if (_kneeUp[side] && knee < KneeDown) _kneeUp[side] = false;

                    // Arm pumping, only while the knees are not giving steps.
                    float hand = body.Hand(side).y - body.Shoulders.y;
                    if (!_handUp[side] && hand > -0.22f && body.HandSpeed(side).y > 0.4f)
                    {
                        _handUp[side] = true;
                        if (_time - _lastKneeStep > 1f && _lastSide != side) Step(side);
                    }
                    else if (_handUp[side] && hand < -0.38f) _handUp[side] = false;
                }
            }
            while (_steps.Count > 0 && _time - _steps.Peek() > 1.2f) _steps.Dequeue();
            Cadence = Mathf.Lerp(Cadence, _steps.Count / 1.2f, 1f - Mathf.Exp(-dt / 0.25f));
            float target = Mathf.Min(Cadence * MetresPerStep * pace, MaxSpeed);
            // Speeds up quicker than it slows down, as a runner does.
            float rate = target > Speed ? 0.45f : 0.8f;
            Speed = Mathf.Lerp(Speed, target, 1f - Mathf.Exp(-dt / rate));
        }

        void Step(int side)
        {
            _lastSide = side;
            _steps.Enqueue(_time);
            Steps++;
            Stepped = true;
            Pose.PoseRecorder.Action("step");
        }
    }
}
