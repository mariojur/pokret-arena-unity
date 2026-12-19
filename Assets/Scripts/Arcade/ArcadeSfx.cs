using PokretArena.Game;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>Sounds and the music loop of the arcade games, made in code like <see cref="Sfx"/>.</summary>
    public static class ArcadeSfx
    {
        const float Tau = Mathf.PI * 2f;
        /// <summary>Beats per minute of the music loop.</summary>
        public const float Tempo = 116f;
        public static float Beat => 60f / Tempo;

        static AudioClip _slice, _hit, _bad, _combo, _tick, _go, _end, _whoosh, _music, _pop, _thud;
        static AudioSource _musicSource;
        static double _musicStart;

        public static AudioClip Slice => _slice != null ? _slice : _slice = Sfx.Make("Slice", 0.32f, (t, n) =>
            n.Next() * 0.35f * Mathf.Exp(-t * 22f) * Mathf.Clamp01(t * 200f)
            + Mathf.Sin(t * Tau * Mathf.Lerp(1800f, 2600f, t * 3f)) * 0.3f * Mathf.Exp(-t * 14f)
            + Mathf.Sin(t * Tau * 3700f) * 0.12f * Mathf.Exp(-t * 20f));

        public static AudioClip Hit => _hit != null ? _hit : _hit = Sfx.Make("Hit", 0.3f, (t, n) =>
            (Mathf.Sin(t * Tau * Mathf.Lerp(150f, 55f, t * 5f)) * 0.9f + n.Smooth(0.5f) * 1.4f * Mathf.Exp(-t * 60f)) * Mathf.Exp(-t * 13f));

        public static AudioClip Bad => _bad != null ? _bad : _bad = Sfx.Make("Bad", 0.5f, (t, n) =>
            (Mathf.Sign(Mathf.Sin(t * Tau * 92f)) * 0.25f + Mathf.Sign(Mathf.Sin(t * Tau * 97f)) * 0.2f) * Mathf.Exp(-t * 5f) * Mathf.Clamp01(t * 100f));

        public static AudioClip Combo => _combo != null ? _combo : _combo = Sfx.Make("Combo", 0.6f, (t, n) =>
        {
            float note = Mathf.Floor(t / 0.09f);
            float f = 660f * Mathf.Pow(2f, new[] { 0f, 4f, 7f, 12f, 16f, 19f, 24f }[Mathf.Min((int)note, 6)] / 12f);
            float local = t - note * 0.09f;
            return (Mathf.Sin(t * Tau * f) * 0.6f + Mathf.Sin(t * Tau * f * 2f) * 0.15f) * Mathf.Exp(-local * 18f) * 0.6f;
        });

        public static AudioClip Tick => _tick != null ? _tick : _tick = Sfx.Make("Tick", 0.18f, (t, n) => Mathf.Sin(t * Tau * 880f) * 0.5f * Mathf.Exp(-t * 18f));
        public static AudioClip Go => _go != null ? _go : _go = Sfx.Make("Go", 0.5f, (t, n) =>
            (Mathf.Sin(t * Tau * 1320f) + Mathf.Sin(t * Tau * 1760f) * 0.5f) * 0.35f * Mathf.Exp(-t * 6f));
        public static AudioClip Pop => _pop != null ? _pop : _pop = Sfx.Make("Pop", 0.15f, (t, n) =>
            Mathf.Sin(t * Tau * Mathf.Lerp(500f, 1200f, t * 8f)) * 0.5f * Mathf.Exp(-t * 30f));
        public static AudioClip Thud => _thud != null ? _thud : _thud = Sfx.Make("Thud", 0.35f, (t, n) =>
            (Mathf.Sin(t * Tau * Mathf.Lerp(90f, 40f, t * 3f)) + n.Smooth(0.2f) * 0.8f) * Mathf.Exp(-t * 10f) * 0.9f);
        public static AudioClip Whoosh => _whoosh != null ? _whoosh : _whoosh = Sfx.Make("Whoosh", 0.5f, (t, n) =>
            n.Smooth(Mathf.Lerp(0.05f, 0.4f, Mathf.Sin(t / 0.5f * Mathf.PI))) * 1.2f * Mathf.Sin(t / 0.5f * Mathf.PI));

        public static AudioClip End => _end != null ? _end : _end = Sfx.Make("End", 1.8f, (t, n) =>
        {
            float a = Chord(t, 523f) * Mathf.Clamp01(1f - Mathf.Abs(t - 0.1f) / 0.4f);
            float b = t > 0.25f ? Chord(t, 659f) * Mathf.Exp(-(t - 0.25f) * 2.2f) : 0f;
            return (a + b) * 0.35f;
        });

        static float Chord(float t, float f) => Mathf.Sin(t * Tau * f) + Mathf.Sin(t * Tau * f * 1.26f) * 0.6f + Mathf.Sin(t * Tau * f * 1.5f) * 0.5f;

        /// <summary>Four bars of an electronic beat: kick, clap, hats, a bass line and a soft chord.</summary>
        static AudioClip Music => _music != null ? _music : _music = MakeMusic();

        static AudioClip MakeMusic()
        {
            float beat = Beat, bars = 4f;
            float length = beat * 4f * bars;
            float[] roots = { 55f, 55f * Mathf.Pow(2f, 8f / 12f), 55f * Mathf.Pow(2f, 3f / 12f), 55f * Mathf.Pow(2f, 10f / 12f) };
            return Sfx.Make("Music", length, (t, n) =>
            {
                float inBeat = t % beat;
                int beatIndex = (int)(t / beat);
                int bar = Mathf.Min(beatIndex / 4, 3);
                float kick = Mathf.Sin(Tau * (45f * inBeat + 90f * (1f - Mathf.Exp(-inBeat * 30f)) / 30f)) * Mathf.Exp(-inBeat * 9f) * 0.75f;
                float offbeat = (t + beat * 0.5f) % beat;
                float hat = n.Next() * Mathf.Exp(-offbeat * 70f) * 0.16f;
                float clap = beatIndex % 2 == 1 ? n.Next() * Mathf.Exp(-inBeat * 25f) * 0.22f : 0f;
                float eighth = t % (beat * 0.5f);
                float root = roots[bar];
                float bassF = root * (((int)(t / (beat * 0.5f)) % 4 == 3) ? 2f : 1f);
                float bass = (Mathf.Repeat(t * bassF, 1f) * 2f - 1f) * 0.22f * Mathf.Exp(-eighth * 6f) * Mathf.Clamp01(inBeat * 20f + 0.3f);
                float padF = root * 4f;
                float pad = (Mathf.Sin(t * Tau * padF) + Mathf.Sin(t * Tau * padF * 1.19f) + Mathf.Sin(t * Tau * padF * 1.5f)) * 0.035f;
                // Ducking the rest under the kick makes the beat pump.
                float duck = 0.55f + 0.45f * Mathf.Clamp01(inBeat / (beat * 0.6f));
                return kick + (hat + clap + bass + pad) * duck;
            });
        }

        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f) => Sfx.Play(clip, volume, pitch);

        /// <summary>Starts the music loop if it is not playing yet.</summary>
        public static void PlayMusic(float volume = 0.55f)
        {
            if (_musicSource == null)
            {
                var holder = new GameObject("Music");
                Object.DontDestroyOnLoad(holder);
                _musicSource = holder.AddComponent<AudioSource>();
                _musicSource.playOnAwake = false;
                _musicSource.loop = true;
                _musicSource.clip = Music;
            }
            _musicVolume = volume;
            _musicSource.volume = Prefs.Music ? volume : 0f;
            if (!_musicSource.isPlaying)
            {
                _musicStart = AudioSettings.dspTime + 0.1;
                _musicSource.PlayScheduled(_musicStart);
            }
        }

        static float _musicVolume = 0.4f;

        /// <summary>Applies the music setting at once.</summary>
        public static void RefreshMusic() => MusicVolume(_musicVolume);

        public static void MusicVolume(float volume)
        {
            _musicVolume = volume;
            if (_musicSource != null) _musicSource.volume = Prefs.Music ? volume : 0f;
        }

        /// <summary>Seconds since the music started, on the sound clock; for things that happen on the beat.</summary>
        public static double MusicTime => _musicSource != null && _musicSource.isPlaying ? AudioSettings.dspTime - _musicStart : Time.timeAsDouble;
    }
}
