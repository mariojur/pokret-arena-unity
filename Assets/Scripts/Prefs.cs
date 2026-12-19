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

        /// <summary>How much faster or busier the games get: 0.8 easy, 1 normal, 1.2 hard.</summary>
        public static float Pace => Difficulty == 0 ? 0.8f : Difficulty == 2 ? 1.2f : 1f;

        public static string DifficultyName(int level) => level == 0 ? "LAKO" : level == 2 ? "TEŠKO" : "NORMALNO";
    }
}
