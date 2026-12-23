using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// What every arcade game shares: the stage, the player's figure, the start card, the countdown, a timed round,
    /// the score with pop-ups, a pause when the player walks away, and the results with the best score.
    /// A game fills in <see cref="OnRoundStart"/> and <see cref="OnPlay"/>.
    /// </summary>
    public abstract class ArcadeGame : MonoBehaviour
    {
        protected enum Phase { Ready, Countdown, Play, Results }

        protected abstract string Title { get; }
        protected abstract string HowTo { get; }
        protected virtual float RoundSeconds => 60f;
        /// <summary>False for matches that end by their own rules (tennis); the clock is then hidden.</summary>
        protected virtual bool Timed => true;
        /// <summary>False while the game stops the clock (a count after a knock-down).</summary>
        protected virtual bool ClockRuns => true;
        /// <summary>The seconds on the clock: of the whole round, or of the game's own part of it.</summary>
        protected virtual float ClockShown => TimeLeft;
        /// <summary>Seconds of the 3-2-1 left, for an entrance shot.</summary>
        protected float CountdownLeft => _countdownLeft;
        protected bool CountingDown => Current == Phase.Countdown;
        /// <summary>A line about the rival for the start card; null for none.</summary>
        protected virtual string RivalLine => null;

        /// <summary>
        /// Alone, the round is a duel with a rival from the ladder in `Rivals` who plays the same round at the next
        /// station: their score rises as they play (shown live under the player's), and the higher score wins. Games
        /// with a rival of their own leave this off.
        /// </summary>
        protected virtual bool ScoreRival => false;

        /// <summary>Alone: did the player win against the game's own rivals (a match, a race)? Brings the confetti.</summary>
        protected virtual bool PlayerWon => Rivals.LastWon;
        string RivalScene => SceneManager.GetActiveScene().name;
        bool RivalWoman => RivalScene.Length % 2 == 0;
        bool Dueling => ScoreRival && PlayerCount < 2 && Session.Current != Session.Mode.Coop;
        int _duelScore, _duelTotal;
        float _duelNext;
        Text _duelText;
        GameObject _duelPanel;
        /// <summary>The rival's score in a duel (for tests and results).</summary>
        public int RivalScore => _duelScore;
        protected virtual ArcadeStage.Theme Theme => ArcadeStage.Theme.Sunny(Outdoor.Place.Beach);
        /// <summary>How the player is drawn: a painted figure, or only gloves for games seen through the player's eyes.</summary>
        protected virtual PlayerAvatar.Style PlayerStyle => PlayerAvatar.Style.Character;
        /// <summary>What the hands hold in first-person games: nothing, boxing gloves, or a racket.</summary>
        protected virtual PlayerAvatar.Gear HandGear => PlayerAvatar.Gear.Bare;
        protected virtual Color Accent => Neon.Cyan;
        protected virtual Color[] HandColors => new[] { Neon.Cyan, Neon.Magenta };
        /// <summary>Kept for the wall game, which handles its second player itself.</summary>
        protected virtual int People => 1;
        /// <summary>One or two can play: two people who raise both hands on the start card both join.</summary>
        protected virtual bool TwoPlayers => false;
        /// <summary>Players in this round: 1 or 2.</summary>
        protected int PlayerCount { get; private set; } = 1;
        /// <summary>Player 2's body, in rounds for two.</summary>
        protected BodySpace Body2 { get; private set; }
        /// <summary>Player 2's figure, in games for two (hidden in rounds for one).</summary>
        protected PlayerAvatar Avatar2 { get; private set; }
        protected BodySpace BodyOf(int player) => player == 0 ? Body : Body2;
        protected PlayerAvatar AvatarOf(int player) => player == 0 ? Avatar : Avatar2;
        /// <summary>Each player's points in a round for two.</summary>
        protected readonly int[] PlayerScores = new int[2];
        public int ScoreOf(int player) => PlayerScores[player];
        public int Players => PlayerCount;
        /// <summary>For tests: the tracker's two people as they were when the round started (player 1 on the left).</summary>
        public bool Joined(int slot) => _joined[slot];
        /// <summary>The key under which the best score is kept.</summary>
        protected virtual string BestKey => "best." + SceneManager.GetActiveScene().name;

        protected ArcadeStage Stage { get; private set; }
        protected BodySpace Body { get; private set; }
        protected PlayerAvatar Avatar { get; private set; }
        protected Phase Current { get; private set; } = Phase.Ready;
        protected int Score { get; private set; }
        protected int Combo => _combos[0];
        protected int BestCombo { get; private set; }
        protected float TimeLeft { get; private set; }
        /// <summary>Seconds of play in this round; stops while paused.</summary>
        protected float PlayTime { get; private set; }
        /// <summary>This round's length (shorter against the clock).</summary>
        protected float RoundLength { get; private set; } = 60f;
        protected bool Paused => _leftPause || _menuPause;
        /// <summary>The game itself asks for both hands above the head (wall and rhythm poses): pausing then needs a longer hold.</summary>
        protected virtual bool HandsUpIsAMove => false;
        /// <summary>The pose the player is asked for right now has both hands above the head, so holding them up is no pause.</summary>
        protected virtual bool HandsUpWanted => false;
        protected static bool BothHandsUpIn(Vector3[] pose) =>
            pose != null && pose.Length > BodySpace.RightWrist && pose[BodySpace.LeftWrist].y > pose[BodySpace.Nose].y && pose[BodySpace.RightWrist].y > pose[BodySpace.Nose].y;
        /// <summary>Seconds both hands must stay above the head to start a round, and to pause one.</summary>
        const float StartHold = 1f, SideCheckSeconds = 8f;
        float PauseHold => HandsUpIsAMove ? 3.5f : 2f;
        bool _leftPause, _menuPause, _sideCheck, _needHandsDown;
        float _handsUpFor, _sideCheckUntil;
        Image _holdRing;
        Text _holdText, _recording;
        RectTransform _pauseMenu;

        /// <summary>For tests: starts the countdown without waiting for the player.</summary>
        public static bool AutoStart { get; set; }
        /// <summary>For tests: a shorter round.</summary>
        public static float? RoundOverride { get; set; }
        public bool Finished => Current == Phase.Results;
        /// <summary>For tests.</summary>
        public bool CheckingSides => _sideCheck;
        public bool InPauseMenu => _menuPause;
        public bool Playing => Current == Phase.Play || Current == Phase.Countdown;
        public int FinalScore => Score;
        /// <summary>The results screen's lines (tests): the big line, the small line and the session's line.</summary>
        public string ResultLines => _resultScore == null ? "" : $"{_resultScore.text} | {_resultBest.text} | {_sessionText.text}".Replace("\n", " ");

        Canvas _canvas;
        RectTransform _card, _results, _hud;
        Text _score, _combo, _timer, _banner, _pause, _resultScore, _resultBest, _countdown, _readyStatus;
        Image _flash;
        GameObject _scorePanel;
        float _bannerUntil, _visibleFor, _hiddenFor, _countdownLeft, _shake, _readySince;
        int _lastCount;
        Vector3 _cameraHome;
        readonly List<(Text text, Vector3 world, float age, float life)> _popups = new List<(Text, Vector3, float, float)>();
        readonly Stack<Text> _spare = new Stack<Text>();

        protected virtual void Start()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            DebugOverlay.Ensure();
            Body = BodySpace.Ensure();
            _slotBodies[0] = Body;
            _slotBodies[1] = BodySpace.EnsureSecond();
            Body2 = _slotBodies[1];
            if (PoseTracker.Instance != null) PoseTracker.Instance.AllowReorder = true;
            Stage = ArcadeStage.Build(Theme);
            _cameraHome = Stage.View.transform.position;
            Avatar = new GameObject("Player").AddComponent<PlayerAvatar>();
            Avatar.handColors = HandColors;
            Avatar.style = PlayerStyle;
            Avatar.gear = HandGear;
            // Player 1 in their profile's colours when alone; in rounds for two the shirts take the players' colours.
            Avatar.shirtColor = TwoPlayers ? PlayersView.Colors[0] : CharacterStyle.Cloth[Profiles.Active(0).shirt].color;
            Avatar.character = TakeCharacter("Player Character");
            if (Avatar.character == null && PlayerStyle == PlayerAvatar.Style.Character)
                Debug.LogWarning("[Arcade] No 'Player Character' in the scene: run 'Pokret Arena/Složi igre' again");
            if (TwoPlayers)
            {
                // Player 1 blue, player 2 coral, everywhere: the labels on the start card, the shirts, the scores.
                Avatar.shirtColor = PlayersView.Colors[0];
                Avatar2 = new GameObject("Player 2").AddComponent<PlayerAvatar>();
                Avatar2.handColors = HandColors;
                Avatar2.style = PlayerStyle;
                Avatar2.gear = HandGear;
                Avatar2.shirtColor = PlayersView.Colors[1];
                Avatar2.source = _slotBodies[1];
                Avatar2.character = TakeCharacter("Player Character 2");
                ShowSecond(false);
            }
            // The second scene character is only for games for two; elsewhere it is not needed.
            else if (People < 2)
                foreach (string spareName in new[] { "Player Character 2", "Player Character 2 Alt" })
                {
                    var spare = GameObject.Find(spareName);
                    if (spare != null) spare.SetActive(false);
                }
            ArcadeSfx.PlayMusic(0.4f);
            BuildScreen();
            Build();
            GraphicsLevel.Apply();
            ShowReady();
        }

        /// <summary>
        /// On the phone the pose tracking shares the processor with the drawing, so the drawing is kept light:
        /// people other than the player cast no shadows, and skinning uses two bones per vertex.
        /// </summary>
        /// <summary>Makes the game's own objects, once.</summary>
        protected virtual void Build() { }
        protected abstract void OnRoundStart();
        protected abstract void OnPlay(float dt);
        protected virtual void OnRoundEnd() { }
        /// <summary>Runs every frame in every phase, for things that move all the time.</summary>
        protected virtual void OnAnyFrame(float dt) { }
        /// <summary>The big line and the small line of the results, split by '|'; null for the score and the best score.</summary>
        protected virtual string ResultText(bool record, int best) => null;
        /// <summary>Hides the two score pills of a round for two, for games with their own.</summary>
        protected void HidePlayerScores() { foreach (var pill in _playerScorePills) if (pill != null) pill.SetActive(false); }
        /// <summary>For games with their own score display.</summary>
        protected void ShowScorePanel(bool show) => _scorePanel.SetActive(show);
        protected Transform ScreenRoot => _canvas.transform;

        void BuildScreen()
        {
            _canvas = UiKit.Canvas("Game Screen", 20, transform);
            var root = _canvas.transform;
            int index = GameCatalog.Find(SceneManager.GetActiveScene().name);
            var entry = index >= 0 ? GameCatalog.Games[index] : new GameCatalog.Entry { title = Title, art = "", color = Look.Teal };

            _flash = UiKit.Panel(root, "Flash", new Color(1f, 1f, 1f, 0f), false);
            UiKit.Fill(_flash.rectTransform);

            _hud = new GameObject("HUD", typeof(RectTransform)).GetComponent<RectTransform>();
            _hud.SetParent(root, false);
            UiKit.Fill(_hud);

            // Top left: the game's picture and name.
            var name = Look.HudPill(_hud, "Game", 40f);
            UiKit.Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -30f), new Vector2(460f, 100f));
            var thumb = Look.Image(name.transform, "Art", Look.Round, Color.white, true);
            Look.Radius(thumb, 30f);
            UiKit.Place(thumb.rectTransform, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(78f, 78f));
            thumb.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            GameArt.Make(thumb.rectTransform, entry.art, entry.color);
            var nameText = Look.Text(name.transform, entry.title, 34, Color.white, TextAnchor.MiddleLeft);
            UiKit.Place(nameText.rectTransform, new Vector2(0f, 0.5f), new Vector2(108f, 0f), new Vector2(340f, 60f));

            // Top middle: the score.
            var scorePanel = Look.HudPill(_hud, "Score", 34f);
            _scorePanel = scorePanel.gameObject;
            UiKit.Place(scorePanel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(320f, 120f));
            var scoreTitle = Look.Text(scorePanel.transform, "BODOVI", 22, Look.MintDeep);
            UiKit.Place(scoreTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(300f, 30f));
            _score = Look.Text(scorePanel.transform, "0", 70, Color.white);
            UiKit.Place(_score.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(300f, 84f));
            // Under it: the rival's score in a duel.
            var duel = Look.HudPill(_hud, "Duel", 24f);
            _duelPanel = duel.gameObject;
            UiKit.Place(duel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(380f, 64f));
            _duelText = Look.Text(duel.transform, "", 30, Color.white);
            UiKit.Fill(_duelText.rectTransform);
            _duelText.supportRichText = true;
            _duelPanel.SetActive(false);
            _combo = Look.Text(_hud, "", 40, Look.Orange);
            UiKit.Place(_combo.rectTransform, new Vector2(1f, 1f), new Vector2(-170f, -290f), new Vector2(340f, 56f));
            Outlined(_combo, Color.white, 4f);

            // Top right: the time, and the way back to the menu under it.
            var timerPanel = Look.HudPill(_hud, "Timer", 34f);
            UiKit.Place(timerPanel.rectTransform, new Vector2(1f, 1f), new Vector2(-36f, -30f), new Vector2(230f, 100f));
            var clock = Look.Image(timerPanel.transform, "Icon", Look.Icon("bolt"), Look.Yellow);
            UiKit.Place(clock.rectTransform, new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(50f, 50f));
            _timer = Look.Text(timerPanel.transform, "60", 60, Color.white);
            UiKit.Place(_timer.rectTransform, new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(140f, 80f));
            _timer.alignment = TextAnchor.MiddleRight;
            var menu = Look.Pill(_hud, "IZBORNIK", Color.white, ToMenu, 24, Look.Icon("back"));
            Look.PlacePill(menu, new Vector2(1f, 1f), new Vector2(-36f, -150f), new Vector2(230f, 70f));

            _banner = Look.Text(root, "", 120, Color.white);
            UiKit.Place(_banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 180f), new Vector2(1800f, 200f));
            Outlined(_banner, Color.white, 6f);
            _countdown = Look.Text(root, "", 280, Color.white);
            UiKit.Place(_countdown.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(800f, 340f));
            Outlined(_countdown, Look.Teal, 8f);
            _pause = Look.Text(root, "", 60, Color.white);
            UiKit.Place(_pause.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1600f, 200f));
            Outlined(_pause, Look.TealDeep, 5f);

            // The ring that fills while both hands are held above the head.
            var ringBack = UiKit.Panel(root, "Hold Ring Back", new Color(0f, 0f, 0f, 0.3f), false);
            ringBack.sprite = UiKit.Ring;
            UiKit.Place(ringBack.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(170f, 170f));
            _holdRing = UiKit.Panel(ringBack.transform, "Hold Ring", Look.Orange, false);
            _holdRing.sprite = UiKit.Ring;
            _holdRing.type = Image.Type.Filled;
            _holdRing.fillMethod = Image.FillMethod.Radial360;
            _holdRing.fillOrigin = (int)Image.Origin360.Top;
            UiKit.Fill(_holdRing.rectTransform);
            _holdText = Look.Text(ringBack.transform, "", 40, Color.white);
            UiKit.Place(_holdText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -70f), new Vector2(900f, 60f));
            Outlined(_holdText, Look.TealDeep, 4f);
            ringBack.gameObject.SetActive(false);

            // The pause menu, opened by holding both hands above the head.
            var pause = Look.Glass(root, "Pause Menu", 40f, 0.92f);
            _pauseMenu = Look.PlaceGlass(pause, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(1000f, 560f));
            var pauseTitle = Look.Text(_pauseMenu, "PAUZA", 80, Look.Teal);
            UiKit.Place(pauseTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(900f, 100f));
            var pauseHint = Look.Text(_pauseMenu, "Pokaži otvorenom rukom na gumb i stisni šaku.", 30, Look.Ink);
            UiKit.Place(pauseHint.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(900f, 50f));
            var resume = Look.Pill(_pauseMenu, "NASTAVI", Look.Green, Resume, 40, Look.Icon("play"));
            Look.PlacePill(resume, new Vector2(0.5f, 0f), new Vector2(0f, 210f), new Vector2(440f, 110f));
            var restart = Look.Pill(_pauseMenu, "ISPOČETKA", Color.white, () => { Resume(); Current = Phase.Results; StartCountdown(); }, 34, Look.Icon("play"));
            Look.PlacePill(restart, new Vector2(0.5f, 0f), new Vector2(-230f, 50f), new Vector2(400f, 100f));
            var quit = Look.Pill(_pauseMenu, "IZBORNIK", Color.white, ToMenu, 34, Look.Icon("games"));
            Look.PlacePill(quit, new Vector2(0.5f, 0f), new Vector2(230f, 50f), new Vector2(400f, 100f));
            _pauseMenu.parent.gameObject.SetActive(false);

            // The start card: the game's picture, what to do, and that it starts by itself when the player is seen.
            // The start card: the camera picture with the players (each joins with both hands up), the game, what to do.
            var card = Look.Glass(root, "Start Card", 40f, 0.9f);
            _card = Look.PlaceGlass(card, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1640f, 720f));
            _cardRoot = (RectTransform)_card.parent;
            _playersView = PlayersView.Create(_card, new Vector2(800f, 600f));
            UiKit.Place(_playersView.Rect, new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(800f, 600f));
            var art = Look.Image(_card, "Art", Look.Round, Color.white, true);
            Look.Radius(art, 22f);
            UiKit.Place(art.rectTransform, new Vector2(0f, 1f), new Vector2(870f, -40f), new Vector2(110f, 110f));
            art.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            GameArt.Make(art.rectTransform, entry.art, entry.color);
            var title = Look.Text(_card, Title, 70, Look.Teal, TextAnchor.MiddleLeft);
            UiKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1000f, -40f), new Vector2(620f, 90f));
            // The mode and who plays: "TURNIR · ANA protiv MARKA".
            _modeLine = Look.Text(_card, ModeLine(), 26, Look.Orange, TextAnchor.MiddleLeft);
            UiKit.Place(_modeLine.rectTransform, new Vector2(0f, 1f), new Vector2(1000f, -128f), new Vector2(620f, 40f));
            var how = Look.Text(_card, HowTo, 28, Look.Ink, TextAnchor.UpperLeft, false);
            how.lineSpacing = 1.1f;
            UiKit.Place(how.rectTransform, new Vector2(0f, 1f), new Vector2(870f, -185f), new Vector2(740f, 250f));
            _readyStatus = Look.Text(_card, "", 32, Look.Orange, TextAnchor.UpperLeft);
            UiKit.Place(_readyStatus.rectTransform, new Vector2(0f, 0f), new Vector2(870f, 140f), new Vector2(740f, 110f));
            var start = Look.Pill(_card, "KRENI", Look.Green, () => StartCountdown(), 46, Look.Icon("play"));
            Look.PlacePill(start, new Vector2(0f, 0f), new Vector2(870f, 30f), new Vector2(330f, 96f));

            // Two scores at the top in rounds for two, in the players' colours.
            for (int p = 0; p < 2; p++)
            {
                var pill = Look.HudPill(_hud, "Player Score", 34f);
                pill.color = new Color(PlayersView.Colors[p].r * 0.5f, PlayersView.Colors[p].g * 0.5f, PlayersView.Colors[p].b * 0.5f, 0.9f);
                UiKit.Place(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(p == 0 ? -190f : 190f, -30f), new Vector2(340f, 120f));
                var label = Look.Text(pill.transform, Profiles.Active(p).name, 24, Color.white);
                _playerScoreLabels[p] = label;
                UiKit.Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(320f, 30f));
                _playerScoreTexts[p] = Look.Text(pill.transform, "0", 64, Color.white);
                UiKit.Place(_playerScoreTexts[p].rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(320f, 80f));
                _playerScorePills[p] = pill.gameObject;
                pill.gameObject.SetActive(false);
            }

            var results = Look.Glass(root, "Results", 40f, 0.92f);
            _results = Look.PlaceGlass(results, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(1200f, 800f));
            _resultsRoot = (RectTransform)_results.parent;
            var trophy = Look.Image(_results, "Trophy", Look.Icon("trophy"), Look.Yellow);
            _trophy = trophy;
            UiKit.Place(trophy.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(90f, 90f));
            var over = Look.Text(_results, "KRAJ RUNDE", 56, Look.Teal);
            UiKit.Place(over.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(1000f, 70f));
            _resultScore = Look.Text(_results, "", 150, Look.Ink);
            UiKit.Place(_resultScore.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(1000f, 170f));
            _resultBest = Look.Text(_results, "", 36, Look.Orange);
            UiKit.Place(_resultBest.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -370f), new Vector2(1100f, 120f));
            // Stars, levels, the party or tournament standing, a challenge done.
            _sessionText = Look.Text(_results, "", 28, Look.TealDeep);
            UiKit.Place(_sessionText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 214f), new Vector2(1120f, 96f));
            var again = Look.Pill(_results, "IGRAJ PONOVO", Look.Green, () => { HideResults(); ShowReady(); }, 40, Look.Icon("play"));
            _again = again;
            Look.PlacePill(again, new Vector2(0.5f, 0f), new Vector2(-240f, 40f), new Vector2(440f, 120f));
            var back = Look.Pill(_results, "IZBORNIK", Color.white, ToMenu, 40, Look.Icon("games"));
            Look.PlacePill(back, new Vector2(0.5f, 0f), new Vector2(240f, 40f), new Vector2(440f, 120f));
            _recording = Look.Text(_results, "", 24, new Color(0.3f, 0.45f, 0.42f));
            UiKit.Place(_recording.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 172f), new Vector2(1000f, 36f));
            _resultsRoot.gameObject.SetActive(false);
        }

        RectTransform _cardRoot, _resultsRoot;
        Text _modeLine, _sessionText;
        Image _trophy;
        Button _again;
        readonly Text[] _playerScoreLabels = new Text[2];

        /// <summary>The mode and the players' names for the start card.</summary>
        static string ModeLine()
        {
            string names = Session.Players > 1 || Session.NeedsTwo ? $"{Profiles.Active(0).name} i {Profiles.Active(1).name}" : Profiles.Active(0).name;
            if (Session.Current == Session.Mode.Tournament) names = $"{Profiles.Active(0).name} protiv {Profiles.Active(1).name}";
            string extra = Session.Current == Session.Mode.Party && Session.Party.Count > 0 ? $" {Mathf.Min(Session.PartyIndex + 1, Session.Party.Count)}/{Session.Party.Count}"
                : Session.Challenge != null ? $" · cilj {Session.Challenge.target}" : "";
            return $"{Session.ModeName}{extra}  ·  {names}";
        }

        /// <summary>A player's name from their profile.</summary>
        protected static string NameOf(int player) => Profiles.Active(player).name;
        PlayersView _playersView;
        readonly Text[] _playerScoreTexts = new Text[2];
        readonly GameObject[] _playerScorePills = new GameObject[2];
        readonly BodySpace[] _slotBodies = new BodySpace[2];
        readonly bool[] _joined = new bool[2];
        readonly float[] _upFor = new float[2], _goneFor = new float[2];
        readonly int[] _combos = new int[2];
        float _lastJoinAt = -99f;
        int _seenReorders;

        /// <summary>Shows or hides player 2's figure.</summary>
        void ShowSecond(bool show)
        {
            if (Avatar2 == null) return;
            Avatar2.gameObject.SetActive(show);
            if (Avatar2.character != null) Avatar2.character.gameObject.SetActive(show);
        }

        static void Outlined(Text text, Color color, float width)
        {
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(width, -width);
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.03f, 0.2f, 0.16f, 0.35f);
            shadow.effectDistance = new Vector2(2f, -width - 4f);
        }

        void ShowReady()
        {
            Current = Phase.Ready;
            // A new round: the winner's crown and the loser's grey go.
            foreach (var crown in FindObjectsByType<Crown>(FindObjectsSortMode.None)) Destroy(crown.gameObject);
            for (int p = 0; p < 2; p++)
                if (AvatarOf(p) != null && AvatarOf(p).character != null) AvatarOf(p).character.tint = Color.clear;
            string rival = RivalLine ?? (ScoreRival ? $"{Rivals.Name(RivalScene, RivalWoman)}  ·  {Rivals.Line(RivalScene)}" : null);
            if (_modeLine != null) _modeLine.text = ModeLine() + (rival != null && !Session.NeedsTwo ? $"  ·  {rival}" : "");
            _readySince = Time.unscaledTime;
            _joined[0] = _joined[1] = false;
            _upFor[0] = _upFor[1] = 0f;
            _resultsRoot.gameObject.SetActive(false);
            if (PoseTracker.Instance != null) PoseTracker.Instance.AllowReorder = true;
            _cardRoot.gameObject.SetActive(true);
            _hud.gameObject.SetActive(false);
            SetCursor(true);
        }

        void StartCountdown()
        {
            if (Current == Phase.Countdown || Current == Phase.Play) return;
            ChoosePlayers();
            Current = Phase.Countdown;
            _cardRoot.gameObject.SetActive(false);
            _resultsRoot.gameObject.SetActive(false);
            _hud.gameObject.SetActive(true);
            _countdownLeft = 3f;
            _lastCount = 4;
            Score = 0;
            _combos[0] = _combos[1] = 0;
            PlayerScores[0] = PlayerScores[1] = 0;
            BestCombo = 0;
            RoundLength = RoundOverride ?? (Timed ? Session.RoundLength(RoundSeconds) : 3600f);
            _timer.transform.parent.gameObject.SetActive(Timed);
            TimeLeft = RoundLength;
            PlayTime = 0f;
            _leftPause = _menuPause = false;
            _needHandsDown = true;
            RefreshHud();
            SetCursor(false);
            _duelScore = 0;
            _duelNext = 2f;
            Rivals.LastWon = false;
            var entry = GameCatalog.Get(RivalScene);
            // What the rival will make by the end: about the game's target score, more for better rivals.
            _duelTotal = Mathf.RoundToInt((entry.HasValue && entry.Value.target > 0 ? entry.Value.target : 1000) * Mathf.Lerp(0.6f, 1.45f, Rivals.Skill(RivalScene)) * RoundLength / Mathf.Max(1f, RoundSeconds) / 5f) * 5;
            _duelPanel.SetActive(Dueling);
            if (Dueling) FileLog.Write($"[Arcade] Duel against {Rivals.Name(RivalScene, RivalWoman)}, skill {Rivals.Skill(RivalScene):0.00}, aiming at {_duelTotal}");
            Replay.Begin();
            Guard(OnRoundStart, "OnRoundStart");
            if (Session.Challenge != null && Session.Challenge.game == SceneManager.GetActiveScene().name)
                ShowBanner($"CILJ: {Session.Challenge.target} BODOVA", Look.Orange, 2.6f);
        }

        void HideResults() => _resultsRoot.gameObject.SetActive(false);

        /// <summary>
        /// Who plays this round: the people who joined with both hands up; for tests everyone seen; otherwise player 1.
        /// During the round the players keep their places even if they walk past each other.
        /// </summary>
        void ChoosePlayers()
        {
            var tracker = PoseTracker.Instance;
            // The slow reorder may not have caught up yet: player 1 is the one on the left from the first frame.
            if (TwoPlayers && tracker != null && tracker.People.PutInOrder())
            {
                _seenReorders = tracker.People.Reorders;
                (_joined[0], _joined[1]) = (_joined[1], _joined[0]);
                (_upFor[0], _upFor[1]) = (_upFor[1], _upFor[0]);
            }
            int[] slots = new int[2];
            int count = 0;
            for (int s = 0; s < 2; s++) if (_joined[s]) slots[count++] = s;
            if (count == 0 && AutoStart)
                for (int s = 0; s < 2; s++) if (_slotBodies[s] != null && _slotBodies[s].Visible) slots[count++] = s;
            if (count == 0) slots[count++] = 0;
            if (!TwoPlayers) count = 1;
            PlayerCount = count;
            Body = _slotBodies[slots[0]];
            Body2 = count > 1 ? _slotBodies[slots[1]] : _slotBodies[1 - slots[0]];
            Avatar.source = Body;
            if (Avatar.character != null) Avatar.character.source = Body;
            if (Avatar2 != null)
            {
                Avatar2.source = Body2;
                if (Avatar2.character != null) Avatar2.character.source = Body2;
                ShowSecond(count > 1);
            }
            foreach (var pill in _playerScorePills) if (pill != null) pill.SetActive(count > 1);
            for (int p = 0; p < 2; p++)
            {
                if (_playerScoreLabels[p] != null) _playerScoreLabels[p].text = Profiles.Active(p).name;
                // The look from the profile; in a round for two the shirt is the player's colour, so both can tell who is who.
                var character = AvatarOf(p) != null ? AvatarOf(p).character : null;
                if (character != null) CharacterStyle.Apply(character.gameObject, Profiles.Active(p), count > 1 ? PlayersView.Colors[p] : (Color?)null);
            }
            ShowScorePanel(count < 2);
            if (tracker != null) tracker.AllowReorder = false;
            FileLog.Write($"[Arcade] {GetType().Name}: round for {count} player(s) (slots {slots[0] + 1}{(count > 1 ? $", {slots[1] + 1}" : "")})");
            OnPlayersChosen();
        }

        /// <summary>After the players for a round are known (<see cref="PlayerCount"/>), before <see cref="OnRoundStart"/>.</summary>
        protected virtual void OnPlayersChosen() { }

        static void ToMenu()
        {
            ArcadeMenu.StartPage = ArcadeMenu.Page.Games;
            SceneFade.Load("MainMenu");
        }

        protected void SetCursor(bool active)
        {
            if (HandCursor.Instance != null) HandCursor.Instance.Active = active;
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            Guard(() => OnAnyFrame(dt), "OnAnyFrame");
            UpdatePopups(dt);
            UpdateEffects(dt);

            bool seen = Body.Visible && (PlayerCount < 2 || Body2.Visible);
            _visibleFor = seen ? _visibleFor + dt : 0f;
            _hiddenFor = seen ? 0f : _hiddenFor + dt;

            switch (Current)
            {
                case Phase.Ready:
                    UpdateReady(seen);
                    break;
                case Phase.Countdown:
                    _countdownLeft -= dt;
                    int count = Mathf.CeilToInt(_countdownLeft);
                    if (count != _lastCount)
                    {
                        _lastCount = count;
                        if (count > 0) ArcadeSfx.Play(ArcadeSfx.Tick, 0.8f);
                        else ArcadeSfx.Play(ArcadeSfx.Go, 0.8f);
                    }
                    _countdown.text = count > 0 ? count.ToString() : "";
                    _countdown.transform.localScale = Vector3.one * (1f + Mathf.Repeat(_countdownLeft, 1f) * 0.4f);
                    if (_countdownLeft <= 0f)
                    {
                        Current = Phase.Play;
                        ShowBanner("KRENI!", Look.Green, 0.8f);
                        if (Avatar != null) Avatar.ClearTrails();
                    }
                    break;
                case Phase.Play:
                    if (_menuPause) break;
                    // When the player leaves, the game waits for them.
                    if (!_leftPause && _hiddenFor > 1.5f && !AutoStart) _leftPause = true;
                    if (_leftPause && _visibleFor > 0.6f) _leftPause = false;
                    _pause.text = !_leftPause ? "" : PlayerCount < 2 ? "Vrati se ispred kamere"
                        : !Body.Visible && !Body2.Visible ? "Vratite se ispred kamere" : $"IGRAČ {(Body.Visible ? 2 : 1)}: vrati se ispred kamere";
                    if (PlayerCount > 1 && Body.Doubtful)
                    {
                        _pause.text = "?  Razmaknite se: ne znam tko je tko";
                        if (Time.time > _doubtMarkAt)
                        {
                            // A question mark over each player's character.
                            _doubtMarkAt = Time.time + 0.7f;
                            for (int p = 0; p < 2; p++)
                                if (AvatarOf(p) != null && AvatarOf(p).character != null && AvatarOf(p).character.isActiveAndEnabled)
                                    Popup("?", AvatarOf(p).character.transform.position + Vector3.up * 2f, Look.Yellow, 110, 0.7f);
                        }
                    }
                    // Both hands above the head, held, open the pause menu.
                    if (HandsUpWanted) _needHandsDown = true;
                    if (HoldHandsUp(PauseHold, HandsUpIsAMove ? "Drži za pauzu…" : "Pauza…", 0.6f)) OpenPauseMenu();
                    if (Paused) break;
                    if (ClockRuns)
                    {
                        PlayTime += dt;
                        TimeLeft -= dt;
                    }
                    Guard(() => OnPlay(dt), "OnPlay");
                    if (Dueling) Duel(dt);
                    if (TimeLeft <= 0f) FinishRound();
                    RefreshHud();
                    break;
            }
        }

        /// <summary>
        /// Before a round: both hands above the head start it. The first time on a camera the player is then asked to
        /// raise only the right hand, because both hands up cannot tell left from right. That check never blocks: it is
        /// skipped after a few seconds.
        /// </summary>
        void UpdateReady(bool seen)
        {
            var tracker = PoseTracker.Instance;
            if (AutoStart) { StartCountdown(); return; }
            if (_sideCheck)
            {
                float left = _sideCheckUntil - Time.unscaledTime;
                _readyStatus.text = $"Sad digni samo DESNU ruku iznad glave… ({Mathf.CeilToInt(Mathf.Max(left, 0f))})";
                SetHold(-1f, "Digni samo DESNU ruku");
                if (tracker != null && tracker.FixSidesFromRaisedRightHand())
                {
                    _sideCheck = false;
                    SetHold(-1f, null);
                    ShowBanner(tracker.SwapSides ? "STRANE OKRENUTE!" : "STRANE SU DOBRE!", Look.Green, 1.2f);
                    ArcadeSfx.Play(ArcadeSfx.Go, 0.6f);
                    StartCountdown();
                }
                else if (left <= 0f)
                {
                    _sideCheck = false;
                    SetHold(-1f, null);
                    FileLog.Write("[Arcade] Side check skipped (no right hand raised in time)");
                    StartCountdown();
                }
                return;
            }
            if (UpdateJoin())
            {
                if (tracker != null && tracker.SidesUnchecked && tracker.HasPose)
                {
                    _sideCheck = true;
                    _sideCheckUntil = Time.unscaledTime + SideCheckSeconds;
                    FileLog.Write("[Arcade] Asking for the right hand to check left and right");
                }
                else StartCountdown();
            }
            else if (Time.unscaledTime - _readySince > 1f && TappedAnywhere()) StartCountdown();
        }

        /// <summary>
        /// Players join by holding both hands above the head. The round starts when everyone seen has joined, or a few
        /// seconds after the first joined if someone else is seen but does not join (a viewer on the sofa).
        /// </summary>
        static bool _widened;

        bool UpdateJoin()
        {
            const float JoinHold = 0.6f, WaitForOthers = 6f;
            var tracker = PoseTracker.Instance;
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            if (tracker != null && tracker.People.Reorders != _seenReorders)
            {
                // The tracker put the players in order (player 1 on the left): their joining moves with them.
                _seenReorders = tracker.People.Reorders;
                (_joined[0], _joined[1]) = (_joined[1], _joined[0]);
                (_upFor[0], _upFor[1]) = (_upFor[1], _upFor[0]);
            }
            int max = TwoPlayers ? 2 : 1, joined = 0, waiting = 0, visible = 0;
            for (int p = 0; p < 2; p++) if (_joined[p]) joined++;
            for (int p = 0; p < 2; p++)
            {
                var body = _slotBodies[p];
                bool seen = body != null && body.Visible;
                _goneFor[p] = seen ? 0f : _goneFor[p] + dt;
                if (!seen)
                {
                    _upFor[p] = 0f;
                    if (_joined[p] && _goneFor[p] > 1.5f) { _joined[p] = false; joined--; FileLog.Write($"[Arcade] Player {p + 1} left before the start"); }
                    if (_playersView != null) _playersView.SetState(p, "", Color.white);
                    continue;
                }
                visible++;
                if (!_joined[p] && joined < max)
                {
                    _upFor[p] = body.BothHandsUp ? _upFor[p] + dt : 0f;
                    if (_upFor[p] >= JoinHold)
                    {
                        _joined[p] = true;
                        joined++;
                        _lastJoinAt = now;
                        ArcadeSfx.Play(ArcadeSfx.Go, 0.6f, p == 0 ? 1f : 1.2f);
                        FileLog.Write($"[Arcade] Player {p + 1} joined");
                    }
                }
                if (!_joined[p] && joined < max) waiting++;
                if (_playersView != null)
                    _playersView.SetState(p, _joined[p] ? "SPREMAN ✓" : joined >= max ? "gleda" : _upFor[p] > 0f ? "drži…" : "digni obje ruke",
                        _joined[p] ? new Color(0.55f, 1f, 0.6f) : Color.white);
            }
            // Player against player, together, and tournament matches wait for both.
            bool needTwo = TwoPlayers && Session.NeedsTwo && !AutoStart;
            if (needTwo && !_widened && tracker != null)
            {
                // Mario's phone was on the rear wide camera: two people side by side hardly fit in its picture.
                _widened = true;
                tracker.PreferUltraWide("a game for two");
            }
            // Never start these for one: in Mario's log of 22.12. "1 NA 1" started for one player the moment the
            // second was first seen, because the wait for a late joiner had long run out.
            if (needTwo && joined == 1)
            {
                int missing = _joined[0] ? 2 : 1;
                _readyStatus.text = waiting == 0
                    ? $"Ovaj način je za DVA igrača.\nIGRAČ {missing}: stani 2–3 m od mobitela, pored prvog igrača."
                    : $"IGRAČ {missing}: digni OBJE ruke iznad glave.\n<size=30>(Ili IZBORNIK za povratak.)</size>";
                return false;
            }
            if (joined == 0)
            {
                _readyStatus.text = visible == 0 ? "Stanite 2–3 metra od mobitela, da vas kamera vidi cijele"
                    : TwoPlayers ? "Tko igra: digni OBJE ruke iznad glave.\nMogu igrati 1 ili 2 igrača." : "Digni OBJE ruke iznad glave za početak";
                SetHold(-1f, null);
                return false;
            }
            float waitFor = waiting == 0 ? 0.8f : WaitForOthers;
            float left = waitFor - (now - _lastJoinAt);
            _readyStatus.text = waiting == 0 ? (joined == 2 ? "Dva igrača – krećemo!" : "Krećemo!")
                : $"Još netko igra? Digni obje ruke ({Mathf.CeilToInt(Mathf.Max(left, 0f))})";
            return left <= 0f;
        }

        /// <summary>Clearly above the head: a guard beside the face or a racket held high must not pause the game.</summary>
        static bool HighAbove(BodySpace body) => body.BothHandsUp && body.Rise > -0.1f && Mathf.Min(body.Hand(0).y, body.Hand(1).y) > body.Head.y + 0.22f;

        /// <summary>True once both hands have been held above the head for <paramref name="seconds"/>; shows a filling ring meanwhile.</summary>
        bool HoldHandsUp(float seconds, string label, float showAfter)
        {
            bool up = Current == Phase.Play ? HighAbove(Body) || (PlayerCount > 1 && HighAbove(Body2)) : Body.BothHandsUp;
            if (!up) _needHandsDown = false;
            if (!up || _needHandsDown)
            {
                _handsUpFor = 0f;
                SetHold(0f, null);
                return false;
            }
            _handsUpFor += Time.unscaledDeltaTime;
            SetHold(_handsUpFor < showAfter ? 0f : _handsUpFor / seconds, label);
            if (_handsUpFor < seconds) return false;
            _handsUpFor = 0f;
            _needHandsDown = true;
            SetHold(0f, null);
            return true;
        }

        /// <summary>Shows the hold ring filled to <paramref name="amount"/> (negative: just the label), or hides it.</summary>
        void SetHold(float amount, string label)
        {
            bool show = label != null && amount != 0f;
            var back = _holdRing.transform.parent.gameObject;
            if (back.activeSelf != show) back.SetActive(show);
            if (!show) return;
            // Over the start card, above it; during play a little above the middle.
            back.transform.SetAsLastSibling();
            ((RectTransform)back.transform).anchoredPosition = new Vector2(0f, _cardRoot.gameObject.activeSelf ? 410f : 250f);
            _holdRing.fillAmount = amount < 0f ? 1f : Mathf.Clamp01(amount);
            _holdText.text = label;
        }

        void OpenPauseMenu()
        {
            _menuPause = true;
            _pauseMenu.parent.gameObject.SetActive(true);
            SetCursor(true);
            ArcadeSfx.Play(ArcadeSfx.Tick, 0.8f);
            FileLog.Write($"[Arcade] {GetType().Name} paused with both hands up");
        }

        void Resume()
        {
            _menuPause = false;
            _needHandsDown = true;
            _pauseMenu.parent.gameObject.SetActive(false);
            SetCursor(Current != Phase.Play && Current != Phase.Countdown);
        }

        static bool TappedAnywhere() => Input.GetMouseButtonDown(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began);

        protected void FinishRound()
        {
            if (Current != Phase.Play) return;
            Current = Phase.Results;
            TimeLeft = 0f;
            OnRoundEnd();
            if (PoseTracker.Instance != null) PoseTracker.Instance.AllowReorder = true;
            string duelNote = null;
            bool duelWon = false;
            if (Dueling)
            {
                // The rival finishes their round too.
                _duelScore = Mathf.Max(_duelScore, Mathf.RoundToInt(_duelTotal * Random.Range(0.92f, 1.08f) / 5f) * 5);
                duelWon = Score > _duelScore;
                if (duelWon) AddPoints(0, 300);
                duelNote = Rivals.Book(RivalScene, duelWon, RivalWoman);
                FileLog.Write($"[Arcade] Duel over: player {Score}, {Rivals.Name(RivalScene, RivalWoman)} {_duelScore}: {(duelWon ? "won" : "lost")}");
            }
            _duelPanel.SetActive(false);
            int best = PlayerPrefs.GetInt(BestKey, 0);
            // Records are kept for rounds for one.
            bool record = PlayerCount < 2 && Score > best;
            if (record)
            {
                PlayerPrefs.SetInt(BestKey, Score);
                PlayerPrefs.Save();
            }
            _resultScore.text = Score.ToString();
            _resultBest.text = record ? "NOVI REKORD!" : $"Rekord: {best}";
            if (BestCombo > 1) _resultBest.text += $"\nNajveći niz: {BestCombo}";
            string custom = PlayerCount > 1 ? TwoPlayerResult() : ResultText(record, best);
            if (custom != null)
            {
                var parts = custom.Split('|');
                _resultScore.text = parts[0];
                _resultBest.text = parts.Length > 1 ? parts[1] : "";
                _resultScore.fontSize = parts[0].Length > 6 ? 96 : 150;
            }
            // Together: one team score.
            bool coop = Session.Current == Session.Mode.Coop && PlayerCount > 1;
            if (coop)
            {
                int team = PlayerScores[0] + PlayerScores[1];
                int teamBest = Profiles.Active(0).Best($"{SceneManager.GetActiveScene().name}.Coop");
                _resultScore.text = $"TIM: {team}";
                _resultScore.fontSize = 110;
                _resultBest.text = $"{NameOf(0)} {PlayerScores[0]}  +  {NameOf(1)} {PlayerScores[1]}\n{(team > teamBest ? "NOVI REKORD TIMA!" : $"Rekord tima: {teamBest}")}";
            }
            if (duelNote != null)
            {
                _resultBest.text = $"{_resultScore.text}  ·  {_resultBest.text}\n{duelNote}".Replace("\n\n", "\n");
                _resultScore.text = $"{(duelWon ? "POBJEDA" : "PORAZ")} {Score} : {_duelScore}";
                _resultScore.fontSize = 96;
            }
            int winner = PlayerCount > 1 && !coop ? Winner() : -1;
            _trophy.color = winner >= 0 ? PlayersView.Colors[winner] : duelNote != null && !duelWon ? new Color(0.6f, 0.65f, 0.7f) : Look.Yellow;
            if (winner >= 0) Celebrate(winner);
            // Confetti over the scene for a winner, a won duel or match, or a new record.
            if (winner >= 0 || duelWon || record || (PlayerCount < 2 && PlayerWon))
            {
                var view = Stage.View.transform;
                Confetti.Cannons(view.position + view.forward * 4.5f + Vector3.up * 0.3f, 3.2f);
            }
            var report = Session.Book(new Session.Outcome
            {
                scene = SceneManager.GetActiveScene().name,
                players = PlayerCount,
                winner = winner,
                scores = PlayerCount > 1 ? new[] { PlayerScores[0], PlayerScores[1] } : new[] { Score, 0 },
            });
            _sessionText.text = report.text;
            _again.onClick.RemoveAllListeners();
            if (report.hasNext) _again.onClick.AddListener(Session.Next);
            else _again.onClick.AddListener(() => { HideResults(); ShowReady(); });
            UiKit.SetText(_again, report.hasNext ? report.next : "IGRAJ PONOVO");
            PoseRecorder.Save();
            var tracker = PoseTracker.Instance;
            _recording.text = tracker != null && tracker.Simulated ? "" : PoseRecorder.On && PoseRecorder.FilePath != null
                ? $"Snimka pokreta: uključena ({System.IO.Path.GetFileName(PoseRecorder.FilePath)}, samo brojevi, bez slike)" : "Snimka pokreta: isključena";
            _resultsRoot.gameObject.SetActive(true);
            _hud.gameObject.SetActive(false);
            // First the best moment again in slow motion, then the results.
            if (Replay.Ready)
            {
                _resultsRoot.gameObject.SetActive(false);
                Replay.Play(Stage.View, () => { if (this != null && Current == Phase.Results) _resultsRoot.gameObject.SetActive(true); });
            }
            _pause.text = "";
            SetCursor(true);
            ArcadeSfx.Ambience(null, 0f);
            ArcadeSfx.Play(record || winner >= 0 || coop ? ArcadeSfx.Fanfare : ArcadeSfx.End, 0.8f);
            Stage.Flash(1f);
            FileLog.Write($"[Arcade] {GetType().Name} round finished: {(PlayerCount > 1 ? $"player 1 {PlayerScores[0]}, player 2 {PlayerScores[1]}, winner {Winner() + 1}" : $"score {Score}")}, best combo {BestCombo}");
        }

        /// <summary>The rival's round: points come in bursts, a little ahead or behind the pace now and then.</summary>
        void Duel(float dt)
        {
            _duelNext -= dt;
            if (_duelNext <= 0f)
            {
                _duelNext = Random.Range(1.2f, 2.8f);
                float left = Mathf.Max(1f, TimeLeft);
                int gain = Mathf.RoundToInt((_duelTotal - _duelScore) * Mathf.Min(1f, _duelNext / left) * Random.Range(0.5f, 1.5f) / 5f) * 5;
                if (gain > 0) _duelScore += gain;
            }
            bool ahead = Score >= _duelScore;
            _duelText.text = $"{Rivals.Name(RivalScene, RivalWoman)}  <b><color=#{(ahead ? "FFFFFF" : "FF8A70")}>{_duelScore}</color></b>  {(ahead ? "· VODIŠ" : "· VODI")}";
        }

        float _doubtMarkAt;
        int _faults;

        /// <summary>
        /// Crash safety: a mistake in a game's own code is written to the log and the game goes on. After many in a
        /// row the round ends normally rather than freezing, so the player can always get back to the menu.
        /// </summary>
        void Guard(System.Action step, string where)
        {
            try
            {
                step();
                if (_faults > 0 && where == "OnPlay") _faults--;
            }
            catch (System.Exception e)
            {
                _faults += 10;
                if (_faults < 60 || _faults % 300 == 0) FileLog.Write($"[Arcade] {GetType().Name}.{where} failed: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
                Debug.LogException(e);
                if (_faults > 300 && Current == Phase.Play)
                {
                    _faults = 0;
                    FileLog.Write($"[Arcade] {GetType().Name}: too many errors, the round ends");
                    FinishRound();
                }
            }
        }

        /// <summary>The winner of a round for two: 0, 1, or -1 for a draw. By points unless a game knows better.</summary>
        protected virtual int Winner() => PlayerScores[0] > PlayerScores[1] ? 0 : PlayerScores[1] > PlayerScores[0] ? 1 : -1;

        /// <summary>The results of a round for two, as "big line|small line".</summary>
        protected virtual string TwoPlayerResult()
        {
            int winner = Winner();
            return (winner < 0 ? "NERIJEŠENO!" : $"POBJEDA: {NameOf(winner)}!") + $"|{NameOf(0)}: {PlayerScores[0]}   ·   {NameOf(1)}: {PlayerScores[1]}";
        }

        void RefreshHud()
        {
            _score.text = Score.ToString();
            for (int p = 0; p < 2; p++) if (_playerScoreTexts[p] != null) _playerScoreTexts[p].text = PlayerScores[p].ToString();
            _timer.text = Mathf.CeilToInt(Mathf.Max(ClockShown, 0f)).ToString();
            _timer.color = ClockShown < 10f ? Look.Orange : Color.white;
            _combo.text = PlayerCount < 2 && Combo > 1 ? $"NIZ x{Combo}" : "";
        }

        /// <summary>Adds points and shows them where they were won.</summary>
        protected void AddScore(int points, Vector3 world, Color color, string text = null) => AddScore(0, points, world, color, text);

        /// <summary>Adds points to one player and shows them where they were won.</summary>
        protected void AddScore(int player, int points, Vector3 world, Color color, string text = null)
        {
            AddPoints(player, points);
            Popup(text ?? (points >= 0 ? $"+{points}" : points.ToString()), world, color, points >= 0 ? 70 : 64);
        }

        /// <summary>Adds points without a pop-up.</summary>
        protected void AddPoints(int points) => AddPoints(0, points);

        protected void AddPoints(int player, int points)
        {
            PlayerScores[player] = Mathf.Max(0, PlayerScores[player] + points);
            Score = PlayerCount > 1 ? Mathf.Max(PlayerScores[0], PlayerScores[1]) : PlayerScores[0];
        }

        protected int ComboOf(int player) => _combos[player];

        protected void AddCombo(int player = 0)
        {
            _combos[player]++;
            BestCombo = Mathf.Max(BestCombo, _combos[player]);
        }

        protected void BreakCombo(int player = 0) => _combos[player] = 0;

        protected void Popup(string text, Vector3 world, Color color, int size = 70, float life = 0.9f)
        {
            var label = _spare.Count > 0 ? _spare.Pop() : NewPopup(size, color);
            label.gameObject.SetActive(true);
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.rectTransform.sizeDelta = new Vector2(700f, 140f);
            _popups.Add((label, world, 0f, life));
        }

        Text NewPopup(int size, Color color)
        {
            var label = Look.Text(_canvas.transform, "", size, color);
            Outlined(label, new Color(0.05f, 0.22f, 0.18f, 0.9f), 4f);
            return label;
        }

        void UpdatePopups(float dt)
        {
            var view = Stage != null ? Stage.View : null;
            var canvasRect = (RectTransform)_canvas.transform;
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var (text, world, age, life) = _popups[i];
                age += dt;
                if (age >= life || view == null)
                {
                    text.gameObject.SetActive(false);
                    _spare.Push(text);
                    _popups.RemoveAt(i);
                    continue;
                }
                _popups[i] = (text, world, age, life);
                Vector3 screen = view.WorldToScreenPoint(world + Vector3.up * age * 0.5f);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out var local);
                text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                text.rectTransform.anchoredPosition = local;
                float t = age / life;
                text.transform.localScale = Vector3.one * (t < 0.15f ? Mathf.Lerp(0.5f, 1.15f, t / 0.15f) : 1f);
                var c = text.color;
                c.a = 1f - Mathf.Clamp01((t - 0.6f) / 0.4f);
                text.color = c;
            }
        }

        protected void ShowBanner(string text, Color color, float seconds)
        {
            _banner.text = text;
            _banner.color = color;
            _bannerUntil = Time.time + seconds;
            _banner.transform.localScale = Vector3.one * 0.6f;
        }

        /// <summary>A short coloured flash over the whole screen.</summary>
        protected void FlashScreen(Color color, float strength = 0.35f)
        {
            color.a = strength;
            _flash.color = color;
        }

        /// <summary>Moves the game camera, for games that need to see further.</summary>
        /// <summary>
        /// A real 3D person built into the scene by the editor, now moved by the player's pose. Player 1's and 2's
        /// characters are dressed from their profiles (body, skin, hair, clothes, gear).
        /// </summary>
        protected static PoseCharacter TakeCharacter(string name)
        {
            int player = name == "Player Character" ? 0 : name == "Player Character 2" ? 1 : -1;
            var person = player >= 0 ? CharacterStyle.TakePlayer(player, Profiles.Active(player)) : GameObject.Find(name);
            if (player >= 0 && person != null) CharacterStyle.Apply(person, Profiles.Active(player));
            if (person == null) return null;
            var character = person.GetComponent<PoseCharacter>();
            return character != null ? character : person.AddComponent<PoseCharacter>();
        }

        /// <summary>A real 3D person for a rival, built into the scene by the editor, playing its own animation.</summary>
        protected static Animator Opponent(int number)
        {
            var person = GameObject.Find("Opponent " + number);
            return person != null ? person.GetComponent<Animator>() : null;
        }

        protected void PlaceCamera(Vector3 position, Vector3 lookAt)
        {
            Stage.View.transform.position = _cameraHome = position;
            Stage.View.transform.rotation = Quaternion.LookRotation(lookAt - position);
        }

        protected void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

        void UpdateEffects(float dt)
        {
            var c = _flash.color;
            c.a = Mathf.MoveTowards(c.a, 0f, dt * 1.6f);
            _flash.color = c;
            if (Time.time > _bannerUntil) _banner.text = "";
            _banner.transform.localScale = Vector3.Lerp(_banner.transform.localScale, Vector3.one, 1f - Mathf.Exp(-dt / 0.06f));

            _shake = Mathf.MoveTowards(_shake, 0f, dt * 0.5f);
            if (Stage != null)
                Stage.View.transform.position = _cameraHome + (Vector3)(Random.insideUnitCircle * _shake);
        }

        /// <summary>A burst of glowing sparks.</summary>
        protected void Burst(Vector3 position, Color color, int count = 24, float speed = 3f, float size = 0.09f)
        {
            Sparks.Burst(position, color, count, speed, size);
        }

        /// <summary>
        /// The end of a round for two: confetti and a golden crown over the winner's character, the loser's character
        /// greyed. First-person games have no characters: the confetti goes up on the winner's side of the screen.
        /// </summary>
        void Celebrate(int winner)
        {
            ArcadeSfx.Play(ArcadeSfx.Cheer, 0.8f);
            for (int p = 0; p < PlayerCount; p++)
            {
                var avatar = AvatarOf(p);
                var character = avatar != null ? avatar.character : null;
                if (character == null)
                {
                    if (p == winner)
                    {
                        var at = Stage.View.transform.position + Stage.View.transform.forward * 3f + Stage.View.transform.right * (winner == 0 ? -1.2f : 1.2f) + Vector3.up * 0.6f;
                        for (int i = 0; i < 3; i++) Sparks.Burst(at + Random.insideUnitSphere * 0.4f, i == 1 ? Look.Yellow : PlayersView.Colors[winner], 40, 3.5f, 0.07f);
                    }
                    continue;
                }
                var head = character.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                if (p == winner)
                {
                    var crown = Crown.Make();
                    crown.position = head.position + Vector3.up * 0.32f;
                    crown.SetParent(head, true);
                    for (int i = 0; i < 3; i++) Sparks.Burst(head.position + Vector3.up * 0.5f + Random.insideUnitSphere * 0.3f, i == 1 ? Look.Yellow : PlayersView.Colors[winner], 40, 3.5f, 0.07f);
                }
                else character.tint = new Color(0.25f, 0.25f, 0.3f, 0.6f);
            }
        }
    }
}
