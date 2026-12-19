using UnityEngine;

namespace PokretArena.Game
{
    /// <summary>Sounds made from code, so that the game needs no sound files.</summary>
    public static class Sfx
    {
        const int Rate = 44100;

        static AudioSource _source, _ambience;
        static AudioClip _click, _whistle, _longWhistle, _kick, _cheer, _groan, _net, _crowd;

        public static AudioClip Click => _click != null ? _click : _click = Make("Click", 0.07f, (t, n) => Mathf.Sin(t * 1400f * Tau) * Mathf.Exp(-t * 60f) * 0.6f);
        public static AudioClip Whistle => _whistle != null ? _whistle : _whistle = Make("Whistle", 0.45f, (t, n) => WhistleTone(t, 0.42f));
        public static AudioClip LongWhistle => _longWhistle != null ? _longWhistle : _longWhistle = Make("Long Whistle", 1.6f,
            (t, n) => WhistleTone(t, 0.32f) + WhistleTone(t - 0.42f, 0.32f) + WhistleTone(t - 0.84f, 0.7f));
        public static AudioClip Kick => _kick != null ? _kick : _kick = Make("Kick", 0.25f,
            (t, n) => (Mathf.Sin(t * Tau * Mathf.Lerp(160f, 60f, t * 4f)) * 0.9f + n.Next() * 0.5f * Mathf.Exp(-t * 90f)) * Mathf.Exp(-t * 18f));
        public static AudioClip Cheer => _cheer != null ? _cheer : _cheer = Make("Cheer", 3.2f, (t, n) =>
            n.Smooth(0.35f) * 2.2f * Mathf.Clamp01(t * 6f) * Mathf.Clamp01((3.2f - t) / 1.6f) * (0.8f + 0.2f * Mathf.Sin(t * 37f)));
        public static AudioClip Groan => _groan != null ? _groan : _groan = Make("Groan", 2.2f, (t, n) =>
            (n.Smooth(0.08f) * 3f + Mathf.Sin(t * Tau * Mathf.Lerp(190f, 130f, t / 2.2f)) * 0.08f) * Mathf.Clamp01(t * 3f) * Mathf.Clamp01((2.2f - t) / 1.2f));
        public static AudioClip Net => _net != null ? _net : _net = Make("Net", 0.4f, (t, n) => n.Smooth(0.25f) * 2f * Mathf.Exp(-t * 9f));
        static AudioClip Crowd => _crowd != null ? _crowd : _crowd = Make("Crowd", 4f, (t, n) =>
            n.Smooth(0.12f) * 2.4f * (0.75f + 0.25f * Mathf.Sin(t * Tau * 0.5f)));

        const float Tau = Mathf.PI * 2f;

        static float WhistleTone(float t, float length)
        {
            if (t < 0f || t > length) return 0f;
            float envelope = Mathf.Clamp01(t * 60f) * Mathf.Clamp01((length - t) * 40f);
            // A pea whistle warbles quickly between two close pitches.
            float pitch = 2900f + 180f * Mathf.Sign(Mathf.Sin(t * Tau * 32f));
            return Mathf.Sin(t * Tau * pitch) * 0.35f * envelope;
        }

        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            var source = Source();
            source.pitch = pitch;
            if (!Prefs.Sounds) return;
            source.PlayOneShot(clip, volume);
        }

        /// <summary>The murmur of the crowd, looped quietly in the background.</summary>
        public static void StartAmbience(float volume)
        {
            Source();
            if (_ambience.clip == null)
            {
                _ambience.clip = Crowd;
                _ambience.loop = true;
            }
            _ambience.volume = volume;
            if (!_ambience.isPlaying) _ambience.Play();
        }

        static AudioSource Source()
        {
            if (_source != null) return _source;
            var holder = new GameObject("Sound");
            Object.DontDestroyOnLoad(holder);
            _source = holder.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _ambience = holder.AddComponent<AudioSource>();
            _ambience.playOnAwake = false;
            return _source;
        }

        /// <summary>Random numbers for noise, plain or smoothed to sound muffled like a distant crowd.</summary>
        public sealed class Noise
        {
            uint _state = 2463534242u;
            float _low;

            public float Next()
            {
                _state ^= _state << 13;
                _state ^= _state >> 17;
                _state ^= _state << 5;
                return _state / (float)uint.MaxValue * 2f - 1f;
            }

            /// <summary>Noise through a simple low-pass filter. A smaller amount is more muffled.</summary>
            public float Smooth(float amount) => _low += (Next() - _low) * amount;
        }

        public static AudioClip Make(string name, float seconds, System.Func<float, Noise, float> wave)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var samples = new float[count];
            var noise = new Noise();
            for (int i = 0; i < count; i++) samples[i] = Mathf.Clamp(wave(i / (float)Rate, noise), -1f, 1f);
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
