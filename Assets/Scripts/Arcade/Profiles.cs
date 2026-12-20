using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The family's player profiles (up to eight): a name, how their character looks, stars and level, and records
    /// per game and per mode. Kept in PlayerPrefs as JSON. Players 1 and 2 each have a chosen profile.
    /// </summary>
    public static class Profiles
    {
        public const int Max = 8;
        const string Key = "profiles.v1";

        [System.Serializable]
        public sealed class Record
        {
            public string key;
            public int value;
        }

        [System.Serializable]
        public sealed class Profile
        {
            public string name = "IGRAČ";
            public bool female;
            public int skin, hair, hairColor, shirt, shorts, shoes, gear;
            public int stars, rounds, wins;
            public List<Record> records = new List<Record>();
            public List<string> done = new List<string>();

            public int Level => Profiles.LevelFor(stars);

            public int Best(string key)
            {
                foreach (var r in records) if (r.key == key) return r.value;
                return 0;
            }

            /// <summary>Keeps the higher value (or the lower, for times); true when it is a new record.</summary>
            public bool SetBest(string key, int value, bool lowerIsBetter = false)
            {
                foreach (var r in records)
                    if (r.key == key)
                    {
                        bool better = lowerIsBetter ? value < r.value : value > r.value;
                        if (better) r.value = value;
                        return better;
                    }
                records.Add(new Record { key = key, value = value });
                return value > 0;
            }
        }

        [System.Serializable]
        sealed class Store
        {
            public List<Profile> list = new List<Profile>();
            public int[] active = { 0, 1 };
        }

        static Store _store;

        static Store Data
        {
            get
            {
                if (_store != null) return _store;
                string json = PlayerPrefs.GetString(Key, "");
                if (!string.IsNullOrEmpty(json))
                {
                    try { _store = JsonUtility.FromJson<Store>(json); }
                    catch (System.Exception e) { Debug.LogWarning("[Profiles] Could not read the profiles: " + e.Message); }
                }
                if (_store == null || _store.list == null || _store.list.Count == 0)
                {
                    // Two ready profiles, so two players can start at once; the family adds their own.
                    _store = new Store();
                    _store.list.Add(new Profile { name = "IGRAČ 1", female = false, skin = 1, hair = 1, hairColor = 1, shirt = 0, shorts = 0, shoes = 0 });
                    _store.list.Add(new Profile { name = "IGRAČ 2", female = true, skin = 0, hair = 3, hairColor = 2, shirt = 1, shorts = 0, shoes = 1 });
                }
                if (_store.active == null || _store.active.Length < 2) _store.active = new[] { 0, Mathf.Min(1, _store.list.Count - 1) };
                return _store;
            }
        }

        public static IReadOnlyList<Profile> All => Data.list;
        public static int Count => Data.list.Count;

        public static void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(Data));
            PlayerPrefs.Save();
        }

        /// <summary>Reads the profiles again from PlayerPrefs (tests).</summary>
        public static void Reload() => _store = null;

        /// <summary>Forgets everything (tests).</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(Key);
            _store = null;
        }

        /// <summary>The profile index player 1 or 2 plays with.</summary>
        public static int ActiveIndex(int player) => Mathf.Clamp(Data.active[player], 0, Data.list.Count - 1);
        public static Profile Active(int player) => Data.list[ActiveIndex(player)];

        public static void SetActive(int player, int index)
        {
            Data.active[player] = Mathf.Clamp(index, 0, Data.list.Count - 1);
            Save();
        }

        /// <summary>The next profile for a player, skipping the one the other player has.</summary>
        public static void NextFor(int player)
        {
            int count = Data.list.Count;
            int index = ActiveIndex(player);
            for (int i = 0; i < count; i++)
            {
                index = (index + 1) % count;
                if (count < 2 || index != ActiveIndex(1 - player)) break;
            }
            SetActive(player, index);
        }

        public static readonly string[] Names =
        {
            "ANA", "MARKO", "LUKA", "MIA", "IVAN", "PETRA", "LANA", "JAKOV", "EMA", "NIKA", "FRAN", "SARA", "TATA", "MAMA", "DJED", "BAKA",
        };

        /// <summary>Adds a profile with a free name from the list; -1 when there are already eight.</summary>
        public static int Create()
        {
            if (Data.list.Count >= Max) return -1;
            string name = $"IGRAČ {Data.list.Count + 1}";
            foreach (var candidate in Names)
                if (Data.list.TrueForAll(p => p.name != candidate)) { name = candidate; break; }
            var profile = new Profile { name = name, female = Data.list.Count % 2 == 1, skin = Data.list.Count % 3, hair = Data.list.Count % 2 == 1 ? 3 : 1, hairColor = Data.list.Count % 4, shirt = Data.list.Count % 6 };
            Data.list.Add(profile);
            Save();
            return Data.list.Count - 1;
        }

        public static void Remove(int index)
        {
            if (Data.list.Count <= 2 || index < 0 || index >= Data.list.Count) return;
            Data.list.RemoveAt(index);
            for (int p = 0; p < 2; p++) Data.active[p] = Mathf.Clamp(Data.active[p] >= index && Data.active[p] > 0 ? Data.active[p] - 1 : Data.active[p], 0, Data.list.Count - 1);
            if (Data.active[0] == Data.active[1]) Data.active[1] = Data.active[0] == 0 ? 1 : 0;
            Save();
        }

        /// <summary>The next free name from the list for a profile.</summary>
        public static void NextName(int index)
        {
            var profile = Data.list[index];
            int at = System.Array.IndexOf(Names, profile.name);
            for (int i = 1; i <= Names.Length; i++)
            {
                string candidate = Names[(at + i + Names.Length) % Names.Length];
                if (Data.list.TrueForAll(p => p == profile || p.name != candidate)) { profile.name = candidate; break; }
            }
            Save();
        }

        public static void Rename(int index, string name)
        {
            name = (name ?? "").Trim().ToUpperInvariant();
            if (name.Length == 0) return;
            if (name.Length > 12) name = name.Substring(0, 12);
            Data.list[index].name = name;
            Save();
        }

        /// <summary>Every level needs a few more stars than the one before: 5, 7, 9...</summary>
        public static int LevelFor(int stars)
        {
            int level = 1, need = 5;
            while (stars >= need) { stars -= need; level++; need += 2; }
            return level;
        }

        /// <summary>Stars collected towards the next level and how many it needs.</summary>
        public static (int have, int need) LevelProgress(int stars)
        {
            int need = 5;
            while (stars >= need) { stars -= need; need += 2; }
            return (stars, need);
        }
    }
}
