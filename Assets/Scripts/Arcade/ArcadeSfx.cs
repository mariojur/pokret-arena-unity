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

        // ---------- Arena sounds (all made here, nothing recorded or copied) ----------

        static AudioClip _bell, _bells, _gun, _cheer, _crowd, _jab, _cross, _hook, _body, _sting, _horn;

        /// <summary>One strike of a boxing bell: a bright metal ring with uneven overtones.</summary>
        public static AudioClip Bell => _bell != null ? _bell : _bell = Sfx.Make("Bell", 2.2f, (t, n) => BellStrike(t));
        /// <summary>Three quick strikes: the end of a round.</summary>
        public static AudioClip Bells => _bells != null ? _bells : _bells = Sfx.Make("Bells", 2.8f, (t, n) =>
            BellStrike(t) + (t > 0.32f ? BellStrike(t - 0.32f) : 0f) + (t > 0.64f ? BellStrike(t - 0.64f) : 0f));

        static float BellStrike(float t)
        {
            const float f = 830f;
            float ring = Mathf.Sin(t * Tau * f) * Mathf.Exp(-t * 1.6f) + Mathf.Sin(t * Tau * f * 2.76f) * 0.5f * Mathf.Exp(-t * 3f)
                + Mathf.Sin(t * Tau * f * 5.4f) * 0.25f * Mathf.Exp(-t * 6f) + Mathf.Sin(t * Tau * f * 8.93f) * 0.12f * Mathf.Exp(-t * 10f);
            return ring * 0.3f * Mathf.Clamp01(t * 800f);
        }

        /// <summary>A starter's pistol: a sharp crack and a short echo.</summary>
        public static AudioClip Gun => _gun != null ? _gun : _gun = Sfx.Make("Gun", 0.9f, (t, n) =>
        {
            float crack = n.Next() * Mathf.Exp(-t * 45f) * 1.1f;
            float thump = Mathf.Sin(t * Tau * Mathf.Lerp(120f, 50f, t * 6f)) * Mathf.Exp(-t * 18f) * 0.7f;
            float echo = t > 0.12f ? n.Smooth(0.25f) * Mathf.Exp(-(t - 0.12f) * 7f) * 0.5f : 0f;
            return crack + thump + echo;
        });

        /// <summary>A crowd roaring up and settling: many voices as filtered noise, with a few rising "whoo"s.</summary>
        public static AudioClip Cheer => _cheer != null ? _cheer : _cheer = MakeCrowd("Cheer", 2.4f, true);
        /// <summary>A crowd murmuring, made to loop.</summary>
        static AudioClip CrowdLoop => _crowd != null ? _crowd : _crowd = MakeCrowd("Crowd", 4f, false);

        static AudioClip MakeCrowd(string name, float seconds, bool cheer)
        {
            float low = 0f, lower = 0f, high = 0f;
            var voices = new[] { 310f, 380f, 450f, 520f, 600f };
            return Sfx.Make(name, seconds, (t, n) =>
            {
                float white = n.Next();
                // A band of noise around the voice range: two low-pass filters, one subtracted from the other.
                low += (white - low) * 0.18f;
                lower += (white - lower) * 0.03f;
                high += ((low - lower) - high) * 0.5f;
                float level;
                if (cheer) level = Mathf.Clamp01(t * 3f) * Mathf.Exp(-Mathf.Max(0f, t - 0.6f) * 1.4f);
                else level = 0.55f + 0.25f * Mathf.Sin(t * Tau * 0.5f) * Mathf.Sin(t * Tau * 0.75f); // repeats every 4 s
                float sound = high * 2.2f * level;
                if (cheer)
                    for (int i = 0; i < voices.Length; i++)
                    {
                        float start = 0.1f + i * 0.13f, local = t - start;
                        if (local < 0f || local > 1.4f) continue;
                        float f = voices[i] * (1f + local * 0.35f) * (1f + 0.02f * Mathf.Sin(local * Tau * 6f));
                        sound += Mathf.Sin(t * Tau * f) * 0.05f * Mathf.Sin(local / 1.4f * Mathf.PI);
                    }
                return sound;
            });
        }

        /// <summary>Punches sound different: a light snap, a heavy cross, a swinging hook, a dull body shot.</summary>
        public static AudioClip Jab => _jab != null ? _jab : _jab = Sfx.Make("Jab", 0.2f, (t, n) =>
            (Mathf.Sin(t * Tau * Mathf.Lerp(260f, 120f, t * 8f)) * 0.6f + n.Next() * 0.9f * Mathf.Exp(-t * 90f)) * Mathf.Exp(-t * 22f));
        public static AudioClip Cross => _cross != null ? _cross : _cross = Sfx.Make("Cross", 0.35f, (t, n) =>
            (Mathf.Sin(t * Tau * Mathf.Lerp(170f, 50f, t * 5f)) * 1f + n.Smooth(0.6f) * 1.5f * Mathf.Exp(-t * 50f)) * Mathf.Exp(-t * 11f));
        public static AudioClip Hook => _hook != null ? _hook : _hook = Sfx.Make("Hook", 0.45f, (t, n) =>
        {
            float swing = t < 0.15f ? n.Smooth(0.15f + t * 2f) * 1.1f * Mathf.Sin(t / 0.15f * Mathf.PI) : 0f;
            float land = t > 0.13f ? (Mathf.Sin((t - 0.13f) * Tau * Mathf.Lerp(150f, 45f, (t - 0.13f) * 5f)) + n.Next() * 0.8f * Mathf.Exp(-(t - 0.13f) * 70f)) * Mathf.Exp(-(t - 0.13f) * 12f) : 0f;
            return swing + land;
        });
        public static AudioClip BodyShot => _body != null ? _body : _body = Sfx.Make("Body", 0.35f, (t, n) =>
            (Mathf.Sin(t * Tau * Mathf.Lerp(110f, 45f, t * 4f)) * 1f + n.Smooth(0.08f) * 1.2f) * Mathf.Exp(-t * 14f));

        /// <summary>A short brass chord under a big call on the screen ("RUNDA 2!", "K.O.!").</summary>
        public static AudioClip Sting => _sting != null ? _sting : _sting = Sfx.Make("Sting", 0.7f, (t, n) =>
        {
            float saw(float f) => Mathf.Repeat(t * f, 1f) * 2f - 1f;
            float chord = saw(233f) + saw(294f) * 0.8f + saw(349f) * 0.7f + saw(466f) * 0.5f;
            return chord * 0.12f * Mathf.Clamp01(t * 60f) * Mathf.Exp(-t * 3.5f);
        });

        /// <summary>A false start: two low honks.</summary>
        public static AudioClip Horn => _horn != null ? _horn : _horn = Sfx.Make("Horn", 0.8f, (t, n) =>
        {
            bool on = t < 0.3f || (t > 0.4f && t < 0.75f);
            float saw = Mathf.Repeat(t * 140f, 1f) * 2f - 1f + (Mathf.Repeat(t * 141.5f, 1f) * 2f - 1f);
            return on ? saw * 0.18f : 0f;
        });

        // ---------- Sounds of the newer games ----------

        static AudioClip _splash, _sizzle, _kick, _click, _whistle, _chime, _fanfare, _stream, _bubbling;

        /// <summary>A paddle in water or a raft hitting a wave.</summary>
        public static AudioClip Splash => _splash != null ? _splash : _splash = Sfx.Make("Splash", 0.6f, (t, n) =>
            n.Smooth(Mathf.Lerp(0.6f, 0.15f, t / 0.6f)) * 1.1f * Mathf.Clamp01(t * 40f) * Mathf.Exp(-t * 6f)
            + Mathf.Sin(t * Tau * Mathf.Lerp(700f, 300f, t * 2f)) * 0.08f * Mathf.Exp(-t * 12f));

        /// <summary>A foot in the lava: a hiss.</summary>
        public static AudioClip Sizzle => _sizzle != null ? _sizzle : _sizzle = Sfx.Make("Sizzle", 0.9f, (t, n) =>
            n.Next() * 0.3f * Mathf.Clamp01(t * 30f) * Mathf.Exp(-t * 3f) * (0.7f + 0.3f * Mathf.Sin(t * Tau * 31f)));

        /// <summary>A foot on a ball.</summary>
        public static AudioClip Kick => _kick != null ? _kick : _kick = Sfx.Make("Kick", 0.3f, (t, n) =>
            (Mathf.Sin(t * Tau * Mathf.Lerp(220f, 70f, t * 5f)) + n.Smooth(0.6f) * 0.9f * Mathf.Exp(-t * 80f)) * Mathf.Exp(-t * 14f));

        /// <summary>A light ball on a bat or a table.</summary>
        public static AudioClip Click => _click != null ? _click : _click = Sfx.Make("Click", 0.08f, (t, n) =>
            (Mathf.Sin(t * Tau * 2100f) * 0.5f + n.Next() * 0.3f) * Mathf.Exp(-t * 70f));

        /// <summary>A referee's whistle.</summary>
        public static AudioClip Whistle => _whistle != null ? _whistle : _whistle = Sfx.Make("Whistle", 0.6f, (t, n) =>
            Mathf.Sin(t * Tau * (2600f + Mathf.Sin(t * Tau * 38f) * 120f)) * 0.3f * Mathf.Clamp01(t * 40f) * Mathf.Clamp01((0.6f - t) * 20f));

        /// <summary>A bright bell tone, for a pad that lights up.</summary>
        public static AudioClip Chime => _chime != null ? _chime : _chime = Sfx.Make("Chime", 0.5f, (t, n) =>
            (Mathf.Sin(t * Tau * 1568f) + Mathf.Sin(t * Tau * 2349f) * 0.4f) * 0.3f * Mathf.Exp(-t * 7f));

        /// <summary>The winner's fanfare: a rising brass line and a held chord.</summary>
        public static AudioClip Fanfare => _fanfare != null ? _fanfare : _fanfare = Sfx.Make("Fanfare", 2f, (t, n) =>
        {
            float saw(float f) => Mathf.Repeat(t * f, 1f) * 2f - 1f;
            float[] notes = { 392f, 523f, 659f, 784f };
            int i = Mathf.Min((int)(t / 0.14f), 3);
            float local = t - i * 0.14f;
            float line = saw(notes[i]) * 0.14f * Mathf.Clamp01(local * 60f) * (i < 3 ? Mathf.Exp(-local * 6f) : Mathf.Exp(-local * 1.4f));
            float chord = t > 0.42f ? (saw(523f) + saw(659f) * 0.8f + saw(392f) * 0.7f) * 0.06f * Mathf.Exp(-(t - 0.42f) * 1.5f) : 0f;
            return line + chord;
        });

        /// <summary>A river under the raft: a soft rushing loop.</summary>
        public static AudioClip Stream => _stream != null ? _stream : _stream = Sfx.Make("Stream", 4f, (t, n) =>
            n.Smooth(0.25f) * 0.35f * (0.8f + 0.2f * Mathf.Sin(t * Tau * 0.5f)) * Mathf.Clamp01(Mathf.Min(t, 4f - t) * 20f));

        /// <summary>Lava: slow deep bubbles.</summary>
        public static AudioClip Bubbling => _bubbling != null ? _bubbling : _bubbling = Sfx.Make("Bubbling", 4f, (t, n) =>
        {
            float bubble = 0f;
            for (int i = 0; i < 6; i++)
            {
                float start = i * 0.66f + (i % 2) * 0.21f, local = t - start;
                if (local > 0f && local < 0.25f) bubble += Mathf.Sin(local * Tau * Mathf.Lerp(90f, 160f, local * 4f)) * Mathf.Exp(-local * 14f) * 0.5f;
            }
            return bubble + n.Smooth(0.05f) * 0.25f;
        });

        static AudioSource _ambienceSource;

        /// <summary>A loop under a game (water, lava); null or 0 stops it. Follows the music setting.</summary>
        public static void Ambience(AudioClip clip, float volume)
        {
            if (_ambienceSource == null)
            {
                if (clip == null || volume <= 0f) return;
                var holder = new GameObject("Ambience");
                _ambienceSource = holder.AddComponent<AudioSource>();
                _ambienceSource.loop = true;
                _ambienceSource.playOnAwake = false;
            }
            if (clip == null || volume <= 0f)
            {
                _ambienceSource.Stop();
                return;
            }
            if (_ambienceSource.clip != clip)
            {
                _ambienceSource.Stop();
                _ambienceSource.clip = clip;
            }
            _ambienceSource.volume = Prefs.Music ? volume : 0f;
            if (!_ambienceSource.isPlaying) _ambienceSource.Play();
        }

        static AudioSource _crowdSource;

        /// <summary>The crowd murmur under a game; 0 stops it. Follows the music setting.</summary>
        public static void Crowd(float volume)
        {
            if (_crowdSource == null)
            {
                if (volume <= 0f) return;
                var holder = new GameObject("Crowd");
                _crowdSource = holder.AddComponent<AudioSource>();
                _crowdSource.loop = true;
                _crowdSource.playOnAwake = false;
                _crowdSource.clip = CrowdLoop;
            }
            _crowdSource.volume = Prefs.Music ? volume : 0f;
            if (volume > 0f && !_crowdSource.isPlaying) _crowdSource.Play();
            if (volume <= 0f) _crowdSource.Stop();
        }

        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            Sfx.Play(clip, volume, pitch);
            // The people in the arena jump up when the crowd cheers.
            if (clip == _cheer && clip != null) { Arena.Excite(volume); CrowdMotion.Excite(volume); }
        }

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
