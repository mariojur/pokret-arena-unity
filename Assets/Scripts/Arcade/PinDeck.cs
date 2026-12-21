using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Ten bowling pins and the ball going through them: real sizes and weights, seen from above. A pin that is hit
    /// slides and falls, and while it falls its length sweeps over its neighbours, as real pins do; pins come back off the
    /// side walls. Plain numbers without Unity's physics, so it is the same on every phone and can be tried without a picture.
    /// The origin is the head pin; +z goes away from the bowler.
    /// </summary>
    public sealed class PinDeck
    {
        public const float BallRadius = 0.108f, PinRadius = 0.06f, PinHeight = 0.38f, Spacing = 0.3048f, Row = 0.264f, HalfLane = 0.53f;
        const float BallMass = 6.4f, PinMass = 1.55f, Step = 1f / 240f, Kickback = 0.68f, Pit = 1.45f;

        public sealed class Pin
        {
            public Vector2 home, at, speed, fall;
            /// <summary>Radians: 0 stands, a quarter turn lies.</summary>
            public float tilt, tiltSpeed;
            public bool down, gone;
        }

        public readonly Pin[] pins = new Pin[10];
        public Vector2 ball, ballSpeed;
        public bool ballIn;
        /// <summary>Pins that were hit in the last <see cref="Run"/>, for the sound.</summary>
        public int struck;
        readonly System.Random _random;
        float _rest;

        public PinDeck(int seed)
        {
            _random = new System.Random(seed);
            int n = 0;
            for (int row = 0; row < 4; row++)
                for (int i = 0; i <= row; i++)
                    pins[n++] = new Pin { home = new Vector2((i - row * 0.5f) * Spacing, row * Row) };
            Rack();
        }

        public void Rack()
        {
            foreach (var pin in pins)
            {
                pin.at = pin.home;
                pin.speed = Vector2.zero;
                pin.tilt = pin.tiltSpeed = 0f;
                pin.down = pin.gone = false;
            }
        }

        /// <summary>Between two balls of a frame: what lies is taken away, what stands is put back on its spot.</summary>
        public void Clear()
        {
            foreach (var pin in pins)
                if (pin.down) pin.gone = true;
                else pin.at = pin.home;
        }

        public int Standing { get { int n = 0; foreach (var pin in pins) if (!pin.down) n++; return n; } }

        /// <summary>The middle of the pins that still stand, sideways: what a good bowler aims at.</summary>
        public float Middle
        {
            get
            {
                float sum = 0f, weight = 0f;
                foreach (var pin in pins) if (!pin.down) { float w = 1f / (1f + pin.home.y * 3f); sum += pin.home.x * w; weight += w; }
                return weight > 0f ? sum / weight : 0f;
            }
        }

        public void Throw(float x, float sideways, float speed)
        {
            ball = new Vector2(x, -0.4f);
            ballSpeed = new Vector2(sideways, speed);
            ballIn = true;
        }

        public void Run(float dt)
        {
            struck = 0;
            for (_rest += dt; _rest >= Step; _rest -= Step) One();
        }

        void One()
        {
            if (ballIn)
            {
                ball += ballSpeed * Step;
                foreach (var pin in pins)
                {
                    if (pin.down) continue;
                    Vector2 d = pin.at - ball;
                    float distance = d.magnitude;
                    if (distance > BallRadius + PinRadius || distance < 1e-4f) continue;
                    Vector2 n = d / distance;
                    float closing = Vector2.Dot(ballSpeed - pin.speed, n);
                    if (closing <= 0f) continue;
                    float push = 1.65f * closing / (1f / BallMass + 1f / PinMass);
                    ballSpeed -= push / BallMass * n;
                    Knock(pin, pin.speed + push / PinMass * n);
                }
                if (ball.y > Pit || Mathf.Abs(ball.x) > HalfLane + 0.1f) ballIn = false;
            }
            foreach (var pin in pins)
            {
                if (!pin.down || pin.gone) continue;
                pin.at += pin.speed * Step;
                pin.speed = Vector2.MoveTowards(pin.speed, Vector2.zero, 3.2f * Step);
                pin.tilt = Mathf.Min(Mathf.PI * 0.5f, pin.tilt + pin.tiltSpeed * Step);
                if (Mathf.Abs(pin.at.x) > Kickback)
                {
                    pin.at.x = Mathf.Sign(pin.at.x) * Kickback;
                    pin.speed.x *= -0.55f;
                    pin.fall.x *= -1f;
                }
                if (pin.at.y > Pit) { pin.gone = true; continue; }
                if (pin.speed.sqrMagnitude < 0.02f && pin.tilt > 1.5f) continue;
                Sweep(pin);
            }
        }

        /// <summary>A falling pin against the ones that still stand.</summary>
        void Sweep(Pin pin)
        {
            float reach = PinHeight * Mathf.Sin(pin.tilt), swing = pin.tilt < Mathf.PI * 0.5f ? pin.tiltSpeed * Mathf.Cos(pin.tilt) * PinHeight : 0f;
            foreach (var other in pins)
            {
                if (other.down || other == pin) continue;
                float along = Mathf.Clamp(Vector2.Dot(other.at - pin.at, pin.fall), 0f, reach);
                Vector2 d = other.at - (pin.at + pin.fall * along);
                float distance = d.magnitude;
                if (distance > PinRadius + 0.05f || distance < 1e-4f) continue;
                Vector2 n = d / distance;
                Vector2 speed = pin.speed + pin.fall * (swing * (reach > 0.01f ? along / reach : 0f));
                float closing = Vector2.Dot(speed, n);
                if (closing < 0.3f) continue;
                pin.speed -= n * (closing * 0.55f);
                Knock(other, n * (closing * 0.88f));
            }
        }

        void Knock(Pin pin, Vector2 speed)
        {
            pin.down = true;
            struck++;
            float angle = ((float)_random.NextDouble() - 0.5f) * 0.35f;
            speed = new Vector2(speed.x * Mathf.Cos(angle) - speed.y * Mathf.Sin(angle), speed.x * Mathf.Sin(angle) + speed.y * Mathf.Cos(angle));
            pin.speed = Vector2.ClampMagnitude(speed, 9f);
            pin.fall = speed.sqrMagnitude > 1e-4f ? speed.normalized : Vector2.up;
            pin.tiltSpeed = 5f + pin.speed.magnitude * 3.4f;
        }
    }

    /// <summary>One bowler's score sheet with the real rules: a strike counts the next two balls, a spare the next one.</summary>
    public sealed class BowlingSheet
    {
        public readonly int frames;
        public readonly List<int> rolls = new List<int>();
        public int frame, ball, standing = 10, strikes, spares, gutters;
        bool _bonus;
        public bool Done { get; private set; }

        public BowlingSheet(int frames) => this.frames = frames;

        /// <summary>Returns true when the next ball gets ten new pins.</summary>
        public bool Roll(int pins)
        {
            rolls.Add(pins);
            standing -= pins;
            bool all = standing == 0;
            if (all && (ball == 0 || standing + pins == 10)) strikes++;
            else if (all) spares++;
            if (pins == 0) gutters++;
            if (frame < frames - 1)
            {
                if (!all && ball == 0) { ball = 1; return false; }
                frame++;
                ball = 0;
                standing = 10;
                return true;
            }
            ball++;
            if (all) { standing = 10; _bonus = true; }
            Done = ball == 3 || (ball == 2 && !_bonus);
            return all;
        }

        /// <summary>The marks of every frame that has begun, and the sum so far.</summary>
        public int Read(string[] marks)
        {
            int sum = 0, r = 0;
            int At(int i) => i < rolls.Count ? rolls[i] : 0;
            string Mark(int n) => n == 0 ? "–" : n.ToString();
            for (int f = 0; f < frames; f++)
            {
                marks[f] = "";
                if (r >= rolls.Count) continue;
                if (f == frames - 1)
                {
                    int left = 10;
                    for (; r < rolls.Count; r++)
                    {
                        sum += rolls[r];
                        bool fresh = left == 10;
                        left -= rolls[r];
                        marks[f] += left == 0 ? (fresh ? "X" : "/") : Mark(rolls[r]);
                        if (left == 0) left = 10;
                    }
                    continue;
                }
                if (rolls[r] == 10)
                {
                    marks[f] = "X";
                    sum += 10 + At(r + 1) + At(r + 2);
                    r++;
                    continue;
                }
                int two = rolls[r] + At(r + 1);
                marks[f] = Mark(rolls[r]) + (r + 1 >= rolls.Count ? "" : two == 10 ? "/" : Mark(rolls[r + 1]));
                sum += two + (two == 10 ? At(r + 2) : 0);
                r += 2;
            }
            return sum;
        }
    }
}
