#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Editor test of the ways to play, with simulated players: profiles and their looks on the characters, player
    /// against player, together, a tournament of three, a party of two games, a daily challenge, against the clock,
    /// and saving the profiles. Each round is a real round played by the games' bots (through <see cref="ArcadeTest"/>).
    /// The family's own profiles are put back at the end. Result: Temp/modes-test.txt.
    /// </summary>
    public sealed class ModesTest : MonoBehaviour
    {
        readonly StringBuilder _report = new StringBuilder();
        int _passed, _total;

        void Awake() => DontDestroyOnLoad(gameObject);

        void Check(string name, bool ok, string detail)
        {
            _total++;
            if (ok) _passed++;
            _report.AppendLine($"{(ok ? "OK  " : "FAIL")} {name} - {detail}");
        }

        IEnumerator Play(string scene, bool two)
        {
            var test = new GameObject("Arcade Test").AddComponent<ArcadeTest>();
            test.scene = scene;
            test.twoPlayers = two;
            float start = Time.realtimeSinceStartup;
            while (test != null && Time.realtimeSinceStartup - start < 120f) yield return null;
            yield return null;
        }

        static ArcadeGame Game => FindAnyObjectByType<ArcadeGame>();

        IEnumerator Start()
        {
            string backup = PlayerPrefs.GetString("profiles.v1", "");
            Profiles.ResetAll();
            Profiles.Create();
            // Player 1 a woman with a cap and thick short hair, player 2 a man with longer hair and wristbands.
            var ana = Profiles.All[0];
            ana.name = "ANA"; ana.female = true; ana.hair = 2; ana.hairColor = 3; ana.skin = 3; ana.shirt = 7; ana.gear = 3;
            var marko = Profiles.All[1];
            marko.name = "MARKO"; marko.female = false; marko.hair = 4; marko.gear = 2; marko.shirt = 5;
            Profiles.All[2].name = "LUKA";
            Profiles.SetActive(0, 0);
            Profiles.SetActive(1, 1);
            Profiles.Save();

            // Player against player in boxing: the characters wear the profiles, the result names the winner.
            Session.SetMode(Session.Mode.Versus);
            yield return Play("Boks", true);
            var p1 = GameObject.Find("Player Character");
            bool female = false, cap = false, hair = false;
            if (p1 != null)
            {
                foreach (var r in p1.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (r.sharedMesh != null && r.sharedMesh.name.Contains("Female")) female = true;
                    if (r.name == "Hair:short02" && r.gameObject.activeInHierarchy) hair = true;
                }
                cap = System.Array.Exists(p1.GetComponentsInChildren<Transform>(true), t => t.name == "Cap");
            }
            Check("player 1's character from the profile", female && hair && cap, $"woman {female}, short hair {hair}, cap {cap}");
            var p2 = GameObject.Find("Player Character 2");
            bool longHair = false, male = false;
            if (p2 != null)
                foreach (var r in p2.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (r.sharedMesh != null && r.sharedMesh.name.Contains("Male") && !r.sharedMesh.name.Contains("Female")) male = true;
                    if (r.name == "Hair:bob01" && r.gameObject.activeInHierarchy) longHair = true;
                }
            Check("player 2's character from the profile", male && longHair, $"man {male}, longer hair {longHair}");
            string lines = Game != null ? Game.ResultLines : "";
            Check("1 na 1: winner by name, stars for both", (lines.Contains("ANA") || lines.Contains("MARKO")) && Profiles.All[0].stars > 0 && Profiles.All[1].stars > 0,
                $"{lines}; stars {Profiles.All[0].stars}/{Profiles.All[1].stars}; crown {FindAnyObjectByType<Crown>() != null}");

            // Together: one team score.
            Session.SetMode(Session.Mode.Coop);
            yield return Play("Rez", true);
            lines = Game != null ? Game.ResultLines : "";
            Check("suradnja: team score", lines.StartsWith("TIM:") && Profiles.All[0].Best("Rez.Coop") > 0, $"{lines}; team record {Profiles.All[0].Best("Rez.Coop")}");

            // A tournament of three: one waits a round (a bye), two matches, a champion.
            Session.StartTournament(new List<int> { 0, 1, 2 }, new List<string> { "Rez" });
            int matches = 0;
            while (Session.NextMatch() is Session.Match match && matches < 4)
            {
                Profiles.SetActive(0, match.a);
                Profiles.SetActive(1, match.b);
                yield return Play(match.game, true);
                matches++;
            }
            Check("turnir: two matches and a champion", matches == 2 && Session.Champion >= 0,
                $"matches {matches}, rounds {Session.Bracket.Count}, champion {(Session.Champion >= 0 ? Profiles.All[Session.Champion].name : "none")}");

            // A party of two games for one player.
            Profiles.SetActive(0, 0);
            Profiles.SetActive(1, 1);
            Session.Players = 1;
            Session.StartParty(2, new List<string> { "Rez", "Boks" }, false);
            var party = new List<string>(Session.Party);
            foreach (var scene in party) yield return Play(scene, false);
            lines = Game != null ? Game.ResultLines : "";
            Check("party: two games in a row, the total", Session.PartyIndex == 2 && lines.Contains("PARTY GOTOV"), $"{string.Join(", ", party)}; {lines}");

            // Today's first challenge, with an easy target.
            var task = Session.Today(Profiles.All[0])[0];
            task.target = 10;
            Session.PlayChallenge(task, false);
            int before = Profiles.All[0].stars;
            yield return Play(task.game, false);
            Check("izazov: done and rewarded", Profiles.All[0].done.Contains(task.id) && Profiles.All[0].stars >= before + 1 + task.stars,
                $"{task.text}, stars {before} -> {Profiles.All[0].stars}");

            // Against the clock: shorter and a little faster.
            Session.SetMode(Session.Mode.TimeAttack);
            Check("utrka s vremenom: shorter, faster", Mathf.Approximately(Session.RoundLength(60f), 36f) && Prefs.Pace > 1.1f, $"60 s round -> {Session.RoundLength(60f)} s, pace {Prefs.Pace:0.00}");
            Session.SetMode(Session.Mode.Free);

            // The profiles survive a restart.
            int stars = Profiles.All[0].stars;
            Profiles.Reload();
            Check("profiles saved", Profiles.Count == 3 && Profiles.All[0].name == "ANA" && Profiles.All[0].stars == stars && Profiles.All[0].gear == 3,
                $"{Profiles.Count} profiles, {Profiles.All[0].name} {Profiles.All[0].stars} stars, level {Profiles.All[0].Level}");

            if (string.IsNullOrEmpty(backup)) PlayerPrefs.DeleteKey("profiles.v1");
            else PlayerPrefs.SetString("profiles.v1", backup);
            PlayerPrefs.Save();
            Profiles.Reload();
            _report.AppendLine($"{_passed} / {_total} OK");
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "Temp", "modes-test.txt"), _report.ToString());
            Debug.Log("[ModesTest]\n" + _report);
            Destroy(gameObject);
        }
    }
}
#endif
