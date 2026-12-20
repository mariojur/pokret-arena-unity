using PokretArena.UI;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>All the games the menu shows, in order. A game whose scene is not in the build shows as coming soon.</summary>
    public static class GameCatalog
    {
        [System.Flags]
        public enum Kind { Sport = 1, Arcade = 2, Fitness = 4, Fun = 8 }

        public struct Entry
        {
            public string scene, title, line, art;
            public Color color;
            public Kind kind;
            public bool twoPlayers;
            public string BestKey => "best." + scene;
            public bool Ready => Application.CanStreamedLevelBeLoaded(scene);
        }

        public static readonly string[] TabNames = { "SVE IGRE", "SPORT", "ARKADA", "FITNESS", "ZABAVA" };

        /// <summary>
        /// The games in the menu. For now only three (Mario, 20.12.): first the tracking, two players and the controls must
        /// be right in one boxing, one slicing and one athletics game; the others come back after that.
        /// </summary>
        public static readonly Entry[] Games =
        {
            new Entry { scene = "Boks", title = "BOKS MEČ", line = "Udaraj, blokiraj, izmiči se", art = "box", color = Look.Orange, kind = Kind.Sport | Kind.Fitness, twoPlayers = true },
            new Entry { scene = "Rez", title = "VOĆNI REZ", line = "Sijeci voće zamahom ruke", art = "fruit", color = Look.Coral, kind = Kind.Arcade | Kind.Fun, twoPlayers = true },
            new Entry { scene = "Sprint", title = "SPRINT 100 M", line = "Trči na mjestu što brže", art = "sprint", color = Look.Coral, kind = Kind.Sport | Kind.Fitness, twoPlayers = true },
        };

        /// <summary>Hidden for now; their scenes are still made, but not put in the build.</summary>
        public static readonly Entry[] Hidden =
        {
            new Entry { scene = "Zid", title = "ZID IDE", line = "Uklopi tijelo u otvor zida", art = "wall", color = Look.Sky, kind = Kind.Arcade | Kind.Fun | Kind.Fitness, twoPlayers = true },
            new Entry { scene = "Ritam", title = "RITAM POZA", line = "Pogodi pozu u ritmu glazbe", art = "dance", color = Look.Berry, kind = Kind.Fun | Kind.Fitness },
            new Entry { scene = "Tenis", title = "TENIS", line = "Odbij lopticu zamahom ruke", art = "tennis", color = Look.Green, kind = Kind.Sport },
            new Entry { scene = "Mjehurici", title = "MJEHURIĆI", line = "Pucaj mjehuriće rukama", art = "bubbles", color = Look.Violet, kind = Kind.Arcade | Kind.Fun },
            new Entry { scene = "Skok", title = "SKOK U DALJ", line = "Zaleti se i skoči", art = "jump", color = Look.Yellow, kind = Kind.Sport | Kind.Fitness },
            new Entry { scene = "Odbojka", title = "ODBOJKA", line = "Odbij loptu preko mreže", art = "volley", color = Look.TealBright, kind = Kind.Sport | Kind.Fun },
        };

        public static bool InTab(Entry game, int tab) => tab == 0 || ((int)game.kind & (1 << (tab - 1))) != 0;

        public static int Best(Entry game) => PlayerPrefs.GetInt(game.BestKey, 0);

        /// <summary>The sum of all best scores; every 1000 points is a level.</summary>
        public static int TotalBest()
        {
            int total = 0;
            foreach (var game in Games) total += Best(game);
            return total;
        }

        public static int Level => 1 + TotalBest() / 1000;
        public static float LevelProgress => (TotalBest() % 1000) / 1000f;

        public static int Find(string scene) => System.Array.FindIndex(Games, g => g.scene == scene);
    }
}
