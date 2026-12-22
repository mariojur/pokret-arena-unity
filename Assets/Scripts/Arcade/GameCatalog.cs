using PokretArena.UI;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>All the games the menu shows, in order. A game whose scene is not in the build shows as coming soon.</summary>
    public static class GameCatalog
    {
        public enum Category { Fight, Athletics, Sport, Arcade, Adventure, Dance }

        public struct Entry
        {
            public string scene, title, line, art;
            public Color color;
            public Category category;
            /// <summary>Two can play at once (against each other); <see cref="coop"/>: they can also play together.</summary>
            public bool twoPlayers, coop;
            /// <summary>A good score for one player in a normal round: the daily challenges start from it.</summary>
            public int target;
            public string BestKey => "best." + scene;
            public bool Ready => Application.CanStreamedLevelBeLoaded(scene);
        }

        public static readonly string[] TabNames = { "SVE", "BORBA", "ATLETIKA", "SPORT", "ARKADA", "AVANTURA", "PLES" };

        /// <summary>The games in the menu, all for one or two players.</summary>
        public static readonly Entry[] Games =
        {
            new Entry { scene = "Boks", title = "BOKS MEČ", line = "Udaraj, blokiraj, izmiči se", art = "box", color = Look.Orange, category = Category.Fight, twoPlayers = true, target = 300 },
            new Entry { scene = "Rez", title = "VOĆNI REZ", line = "Sijeci voće zamahom ruke", art = "fruit", color = Look.Coral, category = Category.Arcade, twoPlayers = true, coop = true, target = 2500 },
            new Entry { scene = "Sprint", title = "SPRINT 100 M", line = "Trči na mjestu što brže", art = "sprint", color = Look.Coral, category = Category.Athletics, twoPlayers = true, coop = true, target = 3000 },
            new Entry { scene = "Skok", title = "SKOK U DALJ", line = "Zaleti se i skoči što dalje", art = "jump", color = Look.Yellow, category = Category.Athletics, twoPlayers = true, target = 1500 },
            new Entry { scene = "Odbojka", title = "ODBOJKA NA PIJESKU", line = "Smeč, prijem i blok", art = "volley", color = Look.TealBright, category = Category.Sport, twoPlayers = true, coop = true, target = 900 },
            new Entry { scene = "Tenis", title = "TENIS", line = "Zamahni u pravi trenutak", art = "tennis", color = Look.Green, category = Category.Sport, twoPlayers = true, coop = true, target = 600 },
            new Entry { scene = "Kuglanje", title = "KUGLANJE", line = "Zamahni, zakrivi, sruši sve", art = "bowling", color = Look.Orange, category = Category.Sport, twoPlayers = true, target = 700 },
            new Entry { scene = "Jetski", title = "UTRKA NA VODI", line = "Tri kruga, naginji se i svladaj valove", art = "jetski", color = Look.TealBright, category = Category.Adventure, twoPlayers = true, target = 1200 },
            new Entry { scene = "Penjanje", title = "PENJANJE", line = "Hvataj, povlači, prvi do zvona", art = "climb", color = Look.Coral, category = Category.Adventure, twoPlayers = true, target = 1000 },
            new Entry { scene = "Ritam", title = "PLESNI DVOBOJ", line = "Pleši u ritmu, pobijedi u dvoboju", art = "dance", color = Look.Berry, category = Category.Dance, twoPlayers = true, coop = true, target = 1200 },
            new Entry { scene = "Izbjegni", title = "BRZI REFLEKSI", line = "Izbjegni prepreke na 3-2-1", art = "reflex", color = Look.Orange, category = Category.Arcade, twoPlayers = true, coop = true, target = 1200 },
            new Entry { scene = "Lava", title = "POD JE LAVA", line = "Stoj samo na kamenim pločama", art = "lava", color = Look.Coral, category = Category.Adventure, twoPlayers = true, target = 900 },
            new Entry { scene = "SkokVis", title = "SKOK U VIS", line = "Zalet, odraz i preko letvice", art = "highjump", color = Look.Sky, category = Category.Athletics, twoPlayers = true, target = 800 },
            new Entry { scene = "Prepone", title = "PREPONE", line = "Trči i preskači prepone", art = "hurdles", color = Look.Coral, category = Category.Athletics, twoPlayers = true, target = 700 },
            new Entry { scene = "Nogomet", title = "NOGOMETNI IZAZOV", line = "Pucaj penale, pa budi vratar", art = "football", color = Look.Green, category = Category.Sport, twoPlayers = true, target = 900 },
            new Entry { scene = "StolniTenis", title = "STOLNI TENIS", line = "Brze izmjene preko mrežice", art = "pingpong", color = Look.Sky, category = Category.Sport, twoPlayers = true, coop = true, target = 700 },
            new Entry { scene = "Gadanje", title = "GAĐANJE META", line = "Baci loptu u sredinu mete", art = "targets", color = Look.Yellow, category = Category.Arcade, twoPlayers = true, coop = true, target = 1500 },
            new Entry { scene = "Refleksi", title = "REFLEKSI", line = "Dotakni svjetlo što brže", art = "lights", color = Look.Violet, category = Category.Arcade, twoPlayers = true, coop = true, target = 2000 },
            new Entry { scene = "Staza", title = "STAZA S PREPREKAMA", line = "Skoči, sagni se, zaobiđi", art = "course", color = Look.Orange, category = Category.Adventure, twoPlayers = true, target = 800 },
            new Entry { scene = "Rijeka", title = "RIJEKA", line = "Upravljaj splavom naginjanjem", art = "river", color = Look.TealBright, category = Category.Adventure, twoPlayers = true, target = 900 },
            new Entry { scene = "Zid", title = "ZID IDE", line = "Uklopi tijelo u otvor zida", art = "wall", color = Look.Sky, category = Category.Arcade, target = 800 },
        };

        /// <summary>Hidden for now; their scenes are still made, but not put in the build.</summary>
        public static readonly Entry[] Hidden =
        {
            new Entry { scene = "Mjehurici", title = "MJEHURIĆI", line = "Pucaj mjehuriće rukama", art = "bubbles", color = Look.Violet, category = Category.Arcade },
        };

        /// <summary>Tab 0 is all games; the others are the categories in order. In modes for two only the games two can play.</summary>
        public static bool InTab(Entry game, int tab) => tab == 0 || (int)game.category == tab - 1;

        public static bool InMode(Entry game, Session.Mode mode) =>
            mode == Session.Mode.Coop ? game.coop : mode == Session.Mode.Versus || mode == Session.Mode.Tournament ? game.twoPlayers : true;

        public static int Best(Entry game) => PlayerPrefs.GetInt(game.BestKey, 0);

        public static int Find(string scene) => System.Array.FindIndex(Games, g => g.scene == scene);

        public static Entry? Get(string scene)
        {
            int i = Find(scene);
            return i >= 0 ? Games[i] : (Entry?)null;
        }
    }
}
