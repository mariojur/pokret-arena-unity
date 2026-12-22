using PokretArena.UI;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The computer's players, each better than the one before. Beating a rival brings the next one; the difficulty in
    /// the settings moves the whole ladder. All names are our own.
    /// </summary>
    public static class Rivals
    {
        public const int Count = 5;
        static readonly string[] Men = { "BRUNO VAL", "TONI GROM", "VID STIJENA", "LEO OLUJA", "ROK VIHOR" };
        static readonly string[] Women = { "IVA VAL", "MARA BURA", "LEA MUNJA", "ENA OLUJA", "NIKA GROM" };

        /// <summary>For tests: a fixed skill, 0..1.</summary>
        public static float? SkillOverride { get; set; }

        static string Key(string scene) => $"rival.{scene}";
        public static int Index(string scene) => Mathf.Clamp(PlayerPrefs.GetInt(Key(scene), 0), 0, Count - 1);
        public static string Name(string scene, bool woman) => (woman ? Women : Men)[Index(scene)];

        /// <summary>Someone else at the same event: <paramref name="step"/> names further on; 0 is the main rival.</summary>
        public static string Other(string scene, int step, bool woman) => (woman ? Women : Men)[(Index(scene) + step) % Count];

        /// <summary>0 a beginner, 1 the hardest there is: LAKO 0.05–0.45, NORMALNO 0.3–0.78, TEŠKO 0.62–1.</summary>
        public static float Skill(string scene)
        {
            if (SkillOverride.HasValue) return SkillOverride.Value;
            int i = Index(scene);
            return Mathf.Clamp01(Prefs.Difficulty == 0 ? 0.05f + 0.1f * i : Prefs.Difficulty == 1 ? 0.3f + 0.12f * i : 0.62f + 0.095f * i);
        }

        public static string Line(string scene) => $"PROTIVNIK {Index(scene) + 1} OD {Count}  ·  {Prefs.DifficultyName(Prefs.Difficulty)}";

        /// <summary>After a match: a win brings the next rival. Returns what to tell the player.</summary>
        /// <summary>Whether the last match booked was won (for the confetti at the results).</summary>
        public static bool LastWon { get; set; }

        public static string Book(string scene, bool won, bool woman)
        {
            LastWon = won;
            string beaten = Name(scene, woman);
            if (!won) return $"{beaten} čeka na revanš";
            int next = Index(scene) + 1;
            if (next >= Count) return "Pobijedio si najjačeg protivnika!";
            if (!SkillOverride.HasValue)
            {
                PlayerPrefs.SetInt(Key(scene), next);
                PlayerPrefs.Save();
            }
            return $"Sljedeći protivnik: {(woman ? Women : Men)[next]}";
        }
    }
}
