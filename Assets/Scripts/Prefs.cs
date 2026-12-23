using UnityEngine;

namespace PokretArena
{
    /// <summary>The player's settings, kept between runs.</summary>
    public static class Prefs
    {
        public static bool Music
        {
            get => PlayerPrefs.GetInt("set.music", 1) == 1;
            set { PlayerPrefs.SetInt("set.music", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool Sounds
        {
            get => PlayerPrefs.GetInt("set.sounds", 1) == 1;
            set { PlayerPrefs.SetInt("set.sounds", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>0 easy, 1 normal, 2 hard.</summary>
        public static int Difficulty
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("set.difficulty", 1), 0, 2);
            set { PlayerPrefs.SetInt("set.difficulty", Mathf.Clamp(value, 0, 2)); PlayerPrefs.Save(); }
        }

        /// <summary>Set by the play mode: against the clock everything is a little faster.</summary>
        public static float PaceBoost { get; set; } = 1f;

        /// <summary>How much faster or busier the games get: 0.8 easy, 1 normal, 1.2 hard (times the mode's boost).</summary>
        public static float Pace => (Difficulty == 0 ? 0.8f : Difficulty == 2 ? 1.2f : 1f) * PaceBoost;

        /// <summary>How far the menu pointer moves for a move of the right hand: 0 calm, 1 normal, 2 fast, 3 fastest.</summary>
        public static int PointerLevel
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("set.pointer", 1), 0, 3);
            set { PlayerPrefs.SetInt("set.pointer", Mathf.Clamp(value, 0, 3)); PlayerPrefs.Save(); }
        }

        /// <summary>The pointer's gain for <see cref="PointerLevel"/>: the hand's box beside the shoulder is this many times smaller.</summary>
        public static float PointerGain => PointerLevel switch { 0 => 0.75f, 2 => 1.3f, 3 => 1.65f, _ => 1f };

        public static string PointerName(int level) => level switch { 0 => "MIRNO", 2 => "BRZO", 3 => "NAJBRŽE", _ => "NORMALNO" };

        public static string DifficultyName(int level) => level == 0 ? "LAKO" : level == 2 ? "TEŠKO" : "NORMALNO";
    }
}
