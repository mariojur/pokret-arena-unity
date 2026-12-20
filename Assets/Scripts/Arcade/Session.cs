using System.Collections.Generic;
using System.Text;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokretArena.Arcade
{
    /// <summary>
    /// How the family is playing now: the mode (free play, player against player, together, a tournament, a party
    /// of random games, the daily challenges, or against the clock), with whom, and what comes next. It lives
    /// across scene loads; after every round <see cref="Report"/> gives the stars, records and the next step.
    /// </summary>
    public static class Session
    {
        public enum Mode { Free, Versus, Coop, Tournament, Party, Challenge, TimeAttack }

        public static readonly (Mode mode, string name, string line, string icon)[] Modes =
        {
            (Mode.Free, "SLOBODNA IGRA", "Bilo koja igra, 1 ili 2 igrača", "play"),
            (Mode.Versus, "1 NA 1", "Dvoje igra jedan protiv drugoga", "people"),
            (Mode.Coop, "SURADNJA", "Dvoje skuplja bodove zajedno", "people"),
            (Mode.Tournament, "TURNIR", "Do 8 igrača, parovi, pobjednik ide dalje", "trophy"),
            (Mode.Party, "PARTY", "Nasumične igre jedna za drugom", "star"),
            (Mode.Challenge, "IZAZOVI", "Tri nova zadatka svaki dan", "level"),
            (Mode.TimeAttack, "UTRKA S VREMENOM", "Kraće runde, brže, svoj rekord", "bolt"),
        };

        public static Mode Current { get; private set; } = Mode.Free;
        /// <summary>1 or 2: how many play, chosen in the menu.</summary>
        public static int Players { get; set; } = 1;
        public static string ModeName => Modes[(int)Current].name;

        /// <summary>Modes where the round waits for two players.</summary>
        public static bool NeedsTwo => Current == Mode.Versus || Current == Mode.Coop || Current == Mode.Tournament;

        public static void SetMode(Mode mode)
        {
            Current = mode;
            if (NeedsTwo) Players = 2;
            Prefs.PaceBoost = mode == Mode.TimeAttack ? 1.15f : 1f;
            Party.Clear();
            if (mode != Mode.Tournament) Bracket.Clear();
            Challenge = null;
        }

        /// <summary>The length of a round in this mode: against the clock, shorter.</summary>
        public static float RoundLength(float seconds) => Current == Mode.TimeAttack ? Mathf.Round(seconds * 0.6f) : seconds;

        public static string RecordKey(string scene) => $"{scene}.{Current}";

        // ---------- Party: random games in a row ----------

        public static readonly List<string> Party = new List<string>();
        public static int PartyIndex { get; private set; }
        public static readonly int[] PartyWins = new int[2], PartyPoints = new int[2];

        public static void StartParty(int games, IList<string> from, bool load = true)
        {
            SetMode(Mode.Party);
            var pool = new List<string>(from);
            var random = new System.Random();
            string last = null;
            for (int i = 0; i < games; i++)
            {
                if (pool.Count == 0) break;
                string pick;
                do pick = pool[random.Next(pool.Count)]; while (pool.Count > 1 && pick == last);
                Party.Add(pick);
                last = pick;
            }
            PartyIndex = 0;
            PartyWins[0] = PartyWins[1] = PartyPoints[0] = PartyPoints[1] = 0;
            FileLog.Write($"[Session] Party: {string.Join(", ", Party)}");
            if (load && Party.Count > 0) Load(Party[0]);
        }

        // ---------- Tournament: pairs, the winner goes on ----------

        public sealed class Match
        {
            public int a, b = -1, winner = -1;
            public string game;
            public int scoreA, scoreB;
            public bool Bye => b < 0;
        }

        /// <summary>The rounds of the tournament; the last list is the round being played.</summary>
        public static readonly List<List<Match>> Bracket = new List<List<Match>>();
        public static readonly List<string> TournamentGames = new List<string>();
        public static int Champion { get; private set; } = -1;

        public static void StartTournament(IList<int> entrants, IList<string> games)
        {
            SetMode(Mode.Tournament);
            TournamentGames.Clear();
            TournamentGames.AddRange(games);
            Champion = -1;
            var order = new List<int>(entrants);
            // A fair draw: shuffled.
            var random = new System.Random();
            for (int i = order.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            Bracket.Add(Pair(order, 0));
            FileLog.Write($"[Session] Tournament with {entrants.Count} players, games {string.Join(", ", games)}");
        }

        static List<Match> Pair(List<int> players, int round)
        {
            var list = new List<Match>();
            for (int i = 0; i < players.Count; i += 2)
            {
                var match = new Match { a = players[i], b = i + 1 < players.Count ? players[i + 1] : -1 };
                match.game = TournamentGames.Count > 0 ? TournamentGames[(round + list.Count) % TournamentGames.Count] : "Boks";
                if (match.Bye) match.winner = match.a;
                list.Add(match);
            }
            return list;
        }

        public static Match NextMatch()
        {
            if (Bracket.Count == 0 || Champion >= 0) return null;
            foreach (var match in Bracket[Bracket.Count - 1]) if (match.winner < 0) return match;
            return null;
        }

        /// <summary>Starts the next match: its two profiles become players 1 and 2.</summary>
        public static void PlayNextMatch()
        {
            var match = NextMatch();
            if (match == null) return;
            Profiles.SetActive(0, match.a);
            Profiles.SetActive(1, match.b);
            Players = 2;
            Load(match.game);
        }

        static void AdvanceBracket()
        {
            var round = Bracket[Bracket.Count - 1];
            if (round.Exists(m => m.winner < 0)) return;
            var winners = round.ConvertAll(m => m.winner);
            if (winners.Count == 1)
            {
                Champion = winners[0];
                FileLog.Write($"[Session] Tournament champion: {Profiles.All[Champion].name}");
                return;
            }
            Bracket.Add(Pair(winners, Bracket.Count));
        }

        public static string RoundName(int round, int rounds)
        {
            int left = rounds - round;
            return left == 1 ? "FINALE" : left == 2 ? "POLUFINALE" : left == 3 ? "ČETVRTFINALE" : $"{round + 1}. KOLO";
        }

        /// <summary>How many rounds the whole tournament has.</summary>
        public static int TotalRounds
        {
            get
            {
                if (Bracket.Count == 0) return 0;
                int players = Bracket[0].Count * 2 - (Bracket[0].Exists(m => m.Bye) ? 1 : 0), rounds = 0;
                while (players > 1) { players = (players + 1) / 2; rounds++; }
                return rounds;
            }
        }

        // ---------- Daily challenges ----------

        public sealed class Task
        {
            public string id, game, text;
            public int target, stars;
        }

        public static Task Challenge { get; private set; }

        /// <summary>Three tasks for today, the same all day: a score to reach in a game, bigger with the level.</summary>
        public static List<Task> Today(Profiles.Profile profile)
        {
            var list = new List<Task>();
            var games = GameCatalog.Games;
            if (games.Length == 0) return list;
            int day = System.DateTime.Now.Year * 1000 + System.DateTime.Now.DayOfYear;
            var random = new System.Random(day);
            var used = new HashSet<int>();
            for (int i = 0; i < 3; i++)
            {
                int index = random.Next(games.Length);
                for (int k = 0; k < games.Length && used.Contains(index) && used.Count < games.Length; k++) index = (index + 1) % games.Length;
                used.Add(index);
                var game = games[index];
                float grow = 1f + 0.08f * (profile.Level - 1) + 0.25f * i;
                int target = Mathf.Max(10, Mathf.RoundToInt(game.target * grow / 10f) * 10);
                list.Add(new Task { id = $"{day}-{i}", game = game.scene, target = target, stars = 2 + i, text = $"{game.title}: {target} bodova" });
            }
            return list;
        }

        public static void PlayChallenge(Task task, bool load = true)
        {
            SetMode(Mode.Challenge);
            Challenge = task;
            Players = 1;
            if (load) Load(task.game);
        }

        // ---------- After a round ----------

        public struct Outcome
        {
            public string scene;
            public int players, winner;
            public int[] scores;
        }

        public struct Report
        {
            public string text, next;
            public bool hasNext;
        }

        /// <summary>
        /// Books a finished round: stars and records for each player's profile, the party or tournament standings, a
        /// challenge done. The text goes under the result; <c>next</c> is the label of the button to go on, if any.
        /// </summary>
        public static Report Book(Outcome round)
        {
            var text = new StringBuilder();
            for (int p = 0; p < round.players; p++)
            {
                var profile = Profiles.Active(p);
                int level = profile.Level;
                int stars = 1;
                profile.rounds++;
                bool coop = Current == Mode.Coop && round.players > 1;
                int value = coop ? round.scores[0] + round.scores[1] : round.scores[p];
                string key = coop ? $"{round.scene}.Coop" : RecordKey(round.scene);
                if (value > 0 && profile.SetBest(key, value)) stars++;
                if (round.players > 1 && !coop && round.winner == p) { stars++; profile.wins++; }
                if (Challenge != null && p == 0 && value >= Challenge.target && !profile.done.Contains(Challenge.id))
                {
                    profile.done.Add(Challenge.id);
                    stars += Challenge.stars;
                    text.Append($"IZAZOV ISPUNJEN! +{Challenge.stars} ★   ");
                }
                profile.stars += stars;
                if (round.players > 1 || p == 0)
                    text.Append($"{profile.name}: +{stars} ★{(profile.Level > level ? $" · RAZINA {profile.Level}!" : "")}   ");
            }
            if (Challenge != null && round.scores[0] < Challenge.target) text.Append($"Izazov: još {Challenge.target - round.scores[0]} do cilja.   ");
            Profiles.Save();

            var report = new Report();
            if (Current == Mode.Party && Party.Count > 0)
            {
                for (int p = 0; p < round.players; p++) PartyPoints[p] += round.scores[p];
                if (round.players > 1 && round.winner >= 0) PartyWins[round.winner]++;
                PartyIndex++;
                bool last = PartyIndex >= Party.Count;
                string table = round.players > 1 ? $"{Profiles.Active(0).name} {PartyWins[0]} : {PartyWins[1]} {Profiles.Active(1).name}" : $"ukupno {PartyPoints[0]} bodova";
                text.Append(last ? $"\nPARTY GOTOV! {table}" + (round.players > 1 && PartyWins[0] != PartyWins[1] ? $" · POBJEDNIK: {Profiles.Active(PartyWins[0] > PartyWins[1] ? 0 : 1).name}" : "")
                    : $"\nPARTY {PartyIndex}/{Party.Count}: {table}");
                report.hasNext = true;
                report.next = last ? "KRAJ PARTYJA" : "SLJEDEĆA IGRA";
            }
            else if (Current == Mode.Tournament && NextMatch() is Match match)
            {
                match.scoreA = round.scores[0];
                match.scoreB = round.scores[1];
                match.winner = round.winner == 1 ? match.b : round.winner == 0 ? match.a : round.scores[1] > round.scores[0] ? match.b : match.a;
                text.Append($"\nU sljedeći krug ide: {Profiles.All[match.winner].name}");
                AdvanceBracket();
                if (Champion >= 0) text.Append($"\nPRVAK TURNIRA: {Profiles.All[Champion].name}!");
                report.hasNext = true;
                report.next = "TURNIR";
            }
            report.text = text.ToString().Trim();
            FileLog.Write($"[Session] {Current} round of {round.scene} booked: {report.text.Replace('\n', ' ')}");
            return report;
        }

        /// <summary>The button after a round in a party or tournament.</summary>
        public static void Next()
        {
            if (Current == Mode.Party && PartyIndex < Party.Count) { Load(Party[PartyIndex]); return; }
            if (Current == Mode.Party) Party.Clear();
            ArcadeMenu.StartPage = Current == Mode.Tournament ? ArcadeMenu.Page.Tournament : ArcadeMenu.Page.Modes;
            PokretArena.UI.SceneFade.Load("MainMenu");
        }

        public static void Load(string scene)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene)) { FileLog.Write($"[Session] Scene {scene} is not in the build"); return; }
            PokretArena.UI.SceneFade.Load(scene);
        }
    }
}
