using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The app's menu on a sunny beach: the home page with the big play button, the game selection,
    /// the settings with the camera check, how to play, and the player's profile.
    /// Everything works with the raised hand (hold still on a button) and by touch.
    /// </summary>
    public sealed partial class ArcadeMenu : MonoBehaviour
    {
        public enum Page { Home, Modes, Games, Settings, Help, Profile, Creator, Tournament, Party, Challenges, Tracking }

        public static ArcadeMenu Instance { get; private set; }
        /// <summary>The page to open with; a game sets it before going back to the menu.</summary>
        public static Page StartPage { get; set; } = Page.Home;

        readonly Dictionary<Page, CanvasGroup> _pages = new Dictionary<Page, CanvasGroup>();
        Page _page;
        Transform _canvas;
        Text _cameraState, _playerState, _level, _statusName;
        Image _cameraDot, _playerDot;

        void Awake() => Instance = this;

        void Start()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            DebugOverlay.Ensure();
            GraphicsLevel.Apply();
            BodySpace.Ensure();
            if (PoseTracker.Instance != null) PoseTracker.Instance.AllowReorder = true;
            var stage = ArcadeStage.Build(ArcadeStage.Theme.Sunny(Outdoor.Place.Beach));
            stage.View.fieldOfView = 46f;
            stage.View.transform.position = new Vector3(0f, 1.55f, -6.2f);
            stage.View.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 1.75f, 4f) - stage.View.transform.position);
            ArcadeSfx.PlayMusic(0.35f);
            if (HandCursor.Instance != null) HandCursor.Instance.Active = true;

            _canvas = UiKit.Canvas("Menu", 10, transform).transform;
            Leaves(_canvas);
            BuildHome(NewPage(Page.Home));
            BuildModes(NewPage(Page.Modes));
            BuildGames(NewPage(Page.Games));
            BuildSettings(NewPage(Page.Settings));
            BuildTracking(NewPage(Page.Tracking));
            BuildHelp(NewPage(Page.Help));
            BuildProfiles(NewPage(Page.Profile));
            BuildCreator(NewPage(Page.Creator));
            BuildTournament(NewPage(Page.Tournament));
            BuildParty(NewPage(Page.Party));
            BuildChallenges(NewPage(Page.Challenges));
            StatusBar(_canvas);
            Show(StartPage, true);
            StartPage = Page.Home;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ---------- Pages ----------

        RectTransform NewPage(Page page)
        {
            var rect = new GameObject(page.ToString(), typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            rect.SetParent(_canvas, false);
            UiKit.Fill(rect);
            var group = rect.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            rect.gameObject.SetActive(false);
            _pages[page] = group;
            return rect;
        }

        public Page Current => _page;

        /// <summary>Opens a page with a short fade and slide.</summary>
        public void Show(Page page, bool instant = false)
        {
            _page = page;
            foreach (var pair in _pages)
            {
                bool on = pair.Key == page;
                pair.Value.interactable = pair.Value.blocksRaycasts = on;
                if (on) pair.Value.gameObject.SetActive(true);
                if (instant) pair.Value.alpha = on ? 1f : 0f;
                if (instant && !on) pair.Value.gameObject.SetActive(false);
            }
            if (!instant) _pages[page].transform.localPosition = new Vector3(0f, -40f, 0f);
            if (page == Page.Profile) RefreshProfiles();
            if (page == Page.Games) RefreshPlayerBar();
            if (page == Page.Creator) RefreshCreator();
            if (page == Page.Tournament) RefreshTournament();
            if (page == Page.Party) RefreshParty();
            if (page == Page.Challenges) RefreshChallenges();
            if (page == Page.Settings) RefreshSettings();
            ShowPreview(page == Page.Creator);
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.25f, 1.4f);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            foreach (var pair in _pages)
            {
                var group = pair.Value;
                if (!group.gameObject.activeSelf) continue;
                bool on = pair.Key == _page;
                group.alpha = Mathf.MoveTowards(group.alpha, on ? 1f : 0f, dt * 5f);
                var t = group.transform;
                t.localPosition = Vector3.Lerp(t.localPosition, Vector3.zero, 1f - Mathf.Exp(-dt / 0.07f));
                t.localScale = Vector3.one * Mathf.Lerp(0.97f, 1f, group.alpha);
                if (!on && group.alpha <= 0f) group.gameObject.SetActive(false);
            }
            if (Time.frameCount % 15 == 0) RefreshStatus();
            if (_page == Page.Settings) UpdateCameraCheck();
            UpdatePreview();
        }

        static void Play(GameCatalog.Entry game)
        {
            if (!game.Ready) return;
            // From the home page's quick start, or after a party or tournament: free play.
            if (Session.Current == Session.Mode.Party || Session.Current == Session.Mode.Tournament || Session.Current == Session.Mode.Challenge)
                Session.SetMode(Session.Mode.Free);
            Session.Load(game.scene);
        }

        // ---------- Home ----------

        void BuildHome(RectTransform page)
        {
            // The logo: two words in the app's colours over an orange swoosh.
            var logo = new GameObject("Logo", typeof(RectTransform)).GetComponent<RectTransform>();
            logo.SetParent(page, false);
            UiKit.Place(logo, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(1200f, 230f));
            var swoosh = Look.Image(logo, "Swoosh", Swoosh, Look.Orange);
            UiKit.Place(swoosh.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(30f, -96f), new Vector2(940f, 300f));
            var words = Look.Text(logo, $"<color=#{ColorUtility.ToHtmlStringRGB(Look.Teal)}>POKRET</color> <color=#{ColorUtility.ToHtmlStringRGB(Look.Orange)}>ARENA</color>", 150, Color.white);
            words.supportRichText = true;
            UiKit.Fill(words.rectTransform);
            var outline = words.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0.95f);
            outline.effectDistance = new Vector2(5f, -5f);
            var depth = words.gameObject.AddComponent<Shadow>();
            depth.effectColor = new Color(0.05f, 0.25f, 0.2f, 0.35f);
            depth.effectDistance = new Vector2(4f, -10f);
            var tagline = Look.Text(page, "IGRAJ   ·   KREĆI SE   ·   ZABAVI SE", 34, Look.TealDeep);
            UiKit.Place(tagline.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -372f), new Vector2(1200f, 50f));
            var glow = tagline.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(1f, 1f, 1f, 0.8f);
            glow.effectDistance = new Vector2(2f, -2f);

            var play = Look.Pill(page, "IGRAJ", Look.TealBright, () => Show(Page.Modes), 76, Look.Icon("play"));
            Look.PlacePill(play, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(600f, 160f));

            var cards = new[]
            {
                ("games", "Načini", "Turnir, party, izazovi", (UnityEngine.Events.UnityAction)(() => Show(Page.Modes)), Look.Orange),
                ("person", "Moj lik", "Izgled i oprema", (UnityEngine.Events.UnityAction)(() => { _editing = Profiles.ActiveIndex(0); Show(Page.Creator); }), Look.Coral),
                ("people", "Profili", "Igrači i rekordi", (UnityEngine.Events.UnityAction)(() => Show(Page.Profile)), Look.Berry),
                ("gear", "Postavke", "Kamera i kalibracija", (UnityEngine.Events.UnityAction)(() => Show(Page.Settings)), Look.Yellow),
                ("help", "Kako se igra", "Postavljanje i pokreti", (UnityEngine.Events.UnityAction)(() => Show(Page.Help)), Look.Sky),
            };
            const float width = 330f, gap = 22f;
            for (int i = 0; i < cards.Length; i++)
            {
                var (icon, title, line, action, accent) = cards[i];
                float x = (i - (cards.Length - 1) * 0.5f) * (width + gap);
                var card = GlassButton(page, title, action, new Vector2(0.5f, 0.5f), new Vector2(x, -205f), new Vector2(width, 170f));
                var badge = Look.Image(card.transform, "Badge", Look.Round, Color.Lerp(Look.Mint, Look.MintDeep, 0.5f), true);
                Look.Radius(badge, 34f);
                UiKit.Place(badge.rectTransform, new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(96f, 96f));
                var mark = Look.Image(badge.transform, "Icon", Look.Icon(icon), Look.Teal);
                UiKit.Place(mark.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(58f, 58f));
                var dot = Look.Image(card.transform, "Accent", UiKit.Circle, accent);
                UiKit.Place(dot.rectTransform, new Vector2(1f, 1f), new Vector2(-22f, -22f), new Vector2(18f, 18f));
                var name = Look.Text(card.transform, title, 32, Look.Ink, TextAnchor.LowerLeft);
                UiKit.Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(136f, 6f), new Vector2(width - 150f, 50f));
                name.rectTransform.pivot = new Vector2(0f, 0f);
                var small = Look.Text(card.transform, line, 22, new Color(0.25f, 0.42f, 0.38f), TextAnchor.UpperLeft, false);
                UiKit.Place(small.rectTransform, new Vector2(0f, 0.5f), new Vector2(136f, -2f), new Vector2(width - 150f, 60f));
                small.rectTransform.pivot = new Vector2(0f, 1f);
            }

            // Quick start: a small picture for every game.
            var row = new GameObject("Quick", typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(page, false);
            UiKit.Place(row, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(1400f, 130f));
            var games = GameCatalog.Games;
            const float tile = 112f, space = 22f;
            for (int i = 0; i < games.Length; i++)
            {
                var game = games[i];
                float x = (i - (games.Length - 1) * 0.5f) * (tile + space);
                var button = Thumb(row, game, new Vector2(x, 0f), tile);
            }
        }

        Button Thumb(Transform parent, GameCatalog.Entry game, Vector2 position, float size)
        {
            var frame = Look.Image(parent, game.title, Look.Round, Color.white, true);
            Look.Radius(frame, 28f);
            frame.raycastTarget = true;
            UiKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, new Vector2(size, size));
            var art = Look.Image(frame.transform, "Art", Look.Round, Color.white, true);
            Look.Radius(art, 24f);
            UiKit.Fill(art.rectTransform, 5f);
            art.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            GameArt.Make(art.rectTransform, game.art, game.color);
            if (!game.Ready)
            {
                var dim = Look.Image(art.transform, "Soon", Look.Round, new Color(1f, 1f, 1f, 0.55f), true);
                UiKit.Fill(dim.rectTransform);
            }
            var button = frame.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => Play(game));
            button.interactable = game.Ready;
            return button;
        }

        // ---------- Games ----------

        int _tab, _first;
        RectTransform _carousel;
        Text _count;
        readonly List<Image> _tabs = new List<Image>(), _dots = new List<Image>();
        readonly List<Text> _tabTexts = new List<Text>();
        RectTransform _dotRow;
        Button _left, _right;
        const int Visible = 4;

        void BuildGames(RectTransform page)
        {
            var title = Look.Text(page, "ODABERI IGRU", 72, Look.Teal);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(1300f, 100f));
            _gamesTitle = title;
            var outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0.9f);
            outline.effectDistance = new Vector2(4f, -4f);
            var back = Look.Pill(page, "NATRAG", Color.white, () => Show(Page.Modes), 30, Look.Icon("back"));
            Look.PlacePill(back, new Vector2(0f, 1f), new Vector2(40f, -130f), new Vector2(260f, 86f));

            for (int i = 0; i < GameCatalog.TabNames.Length; i++)
            {
                int index = i;
                float x = (i - (GameCatalog.TabNames.Length - 1) * 0.5f) * 226f;
                var tab = GlassButton(page, GameCatalog.TabNames[i], () => { _tab = index; _first = 0; FillCarousel(); }, new Vector2(0.5f, 1f), new Vector2(x, -232f), new Vector2(210f, 78f), 39f);
                _tabs.Add(tab);
                var text = Look.Text(tab.transform, GameCatalog.TabNames[i], 28, Look.Ink);
                UiKit.Fill(text.rectTransform);
                _tabTexts.Add(text);
            }

            _carousel = new GameObject("Carousel", typeof(RectTransform)).GetComponent<RectTransform>();
            _carousel.SetParent(page, false);
            UiKit.Place(_carousel, new Vector2(0.5f, 0.5f), new Vector2(0f, -72f), new Vector2(1600f, 600f));
            _left = RoundButton(page, "left", () => { _first = Mathf.Max(0, _first - 1); FillCarousel(); }, new Vector2(-860f, -72f));
            _right = RoundButton(page, "right", () => { _first++; FillCarousel(); }, new Vector2(860f, -72f));

            _dotRow = new GameObject("Dots", typeof(RectTransform)).GetComponent<RectTransform>();
            _dotRow.SetParent(page, false);
            UiKit.Place(_dotRow, new Vector2(0.5f, 0f), new Vector2(0f, 148f), new Vector2(600f, 30f));
            var countPill = Look.Image(page, "Count", Look.Round, Look.Hud, true);
            Look.Radius(countPill, 30f);
            UiKit.Place(countPill.rectTransform, new Vector2(1f, 0f), new Vector2(-60f, 50f), new Vector2(200f, 64f));
            BuildPlayerBar(page);
            _count = Look.Text(countPill.transform, "", 30, Color.white);
            UiKit.Fill(_count.rectTransform);
        }

        void FillCarousel()
        {
            if (_carousel == null) return;
            for (int i = _carousel.childCount - 1; i >= 0; i--) Destroy(_carousel.GetChild(i).gameObject);
            var list = new List<GameCatalog.Entry>();
            foreach (var game in GameCatalog.Games)
                if (GameCatalog.InTab(game, _tab) && GameCatalog.InMode(game, Session.Current)) list.Add(game);
            int pages = Mathf.Max(1, list.Count - Visible + 1);
            _first = Mathf.Clamp(_first, 0, pages - 1);
            int shown = Mathf.Min(Visible, list.Count);
            for (int i = 0; i < shown; i++)
            {
                float x = (i - (shown - 1) * 0.5f) * 395f;
                Card(_carousel, list[_first + i], new Vector2(x, 0f));
            }
            _left.interactable = _first > 0;
            _right.interactable = _first < pages - 1;
            _left.transform.parent.gameObject.SetActive(pages > 1);
            _right.transform.parent.gameObject.SetActive(pages > 1);

            for (int i = 0; i < _tabs.Count; i++)
            {
                bool on = i == _tab;
                _tabs[i].color = on ? Look.Teal : new Color(1f, 1f, 1f, 0.8f);
                _tabTexts[i].color = on ? Color.white : Look.Ink;
            }
            foreach (var dot in _dots) Destroy(dot.gameObject);
            _dots.Clear();
            for (int i = 0; i < pages && pages > 1; i++)
            {
                var dot = Look.Image(_dotRow, "Dot", UiKit.Circle, i == _first ? Look.Teal : new Color(1f, 1f, 1f, 0.85f));
                float size = i == _first ? 22f : 16f;
                UiKit.Place(dot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2((i - (pages - 1) * 0.5f) * 36f, 0f), new Vector2(size, size));
                _dots.Add(dot);
            }
            int ready = list.FindAll(g => g.Ready).Count;
            _count.text = list.Count == 1 ? "1 igra" : list.Count < 5 ? $"{list.Count} igre" : $"{list.Count} igara";
        }

        void Card(Transform parent, GameCatalog.Entry game, Vector2 position)
        {
            var card = GlassButton(parent, game.title, () => Play(game), new Vector2(0.5f, 0.5f), position, new Vector2(370f, 560f), 32f, 0.88f);
            var button = card.GetComponent<Button>();
            button.interactable = game.Ready;
            var art = Look.Image(card.transform, "Art", Look.Round, Color.white, true);
            Look.Radius(art, 26f);
            UiKit.Place(art.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(342f, 310f));
            art.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            GameArt.Make(art.rectTransform, game.art, game.color);
            if (game.twoPlayers)
            {
                var badge = Look.HudPill(art.transform, "Two", 22f);
                UiKit.Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(14f, -14f), new Vector2(150f, 46f));
                var text = Look.Text(badge.transform, "1–2 IGRAČA", 22, Color.white);
                UiKit.Fill(text.rectTransform);
            }
            var name = Look.Text(card.transform, game.title, 40, Look.Ink);
            UiKit.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -338f), new Vector2(350f, 54f));
            var line = Look.Text(card.transform, game.line, 24, new Color(0.25f, 0.42f, 0.38f), TextAnchor.MiddleCenter, false);
            UiKit.Place(line.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -394f), new Vector2(330f, 40f));
            int best = Profiles.Active(0).Best(Session.RecordKey(game.scene));
            if (best > 0)
            {
                var record = Look.Text(card.transform, $"Rekord: {best}", 22, Look.Orange);
                UiKit.Place(record.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -430f), new Vector2(330f, 32f));
            }
            var action = Look.Image(card.transform, "Action", Look.Round, game.Ready ? Look.TealBright : new Color(0.75f, 0.8f, 0.79f), true);
            Look.Radius(action, 33f);
            UiKit.Place(action.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(240f, 66f));
            var actionText = Look.Text(action.transform, game.Ready ? "IGRAJ" : "USKORO", 30, Color.white);
            UiKit.Fill(actionText.rectTransform);
        }

        // ---------- Settings ----------

        int _section;
        readonly List<Image> _sectionButtons = new List<Image>();
        readonly List<Text> _sectionTexts = new List<Text>();
        readonly List<GameObject> _sections = new List<GameObject>();
        PlayersView _view;
        readonly Image[] _checkDots = new Image[3];
        readonly Text[] _checkTexts = new Text[3];
        Text _calibrateNote, _musicText, _soundsText, _difficultyText;
        Button _cameraButton, _sidesButton, _engineButton, _modelButton, _statsButton;
        float _calibrateUntil;

        void BuildSettings(RectTransform page)
        {
            var title = Look.Text(page, "POSTAVKE", 76, Look.Teal);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1000f, 90f));
            title.gameObject.AddComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.9f);
            Back(page);
            var panel = Look.Glass(page, "Settings", 36f, 0.86f);
            Look.PlaceGlass(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(1640f, 760f));

            string[] names = { "Kamera i kalibracija", "Igrači", "Zvuk i pokazivač", "Težina i grafika", "Jezik", "O igri" };
            string[] icons = { "camera", "people", "sound", "level", "globe", "info" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var item = Look.Image(panel.transform, names[i], Look.Round, Color.clear, true);
                Look.Radius(item, 26f);
                item.raycastTarget = true;
                UiKit.Place(item.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -34f - i * 106f), new Vector2(430f, 92f));
                item.gameObject.AddComponent<Button>().onClick.AddListener(() => ShowSection(index));
                var mark = Look.Image(item.transform, "Icon", Look.Icon(icons[i]), Look.Teal);
                UiKit.Place(mark.rectTransform, new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(46f, 46f));
                var text = Look.Text(item.transform, names[i], 30, Look.Ink, TextAnchor.MiddleLeft, false);
                UiKit.Place(text.rectTransform, new Vector2(0f, 0.5f), new Vector2(90f, 0f), new Vector2(330f, 60f));
                _sectionButtons.Add(item);
                _sectionTexts.Add(text);
            }
            var divider = Look.Image(panel.transform, "Divider", null, new Color(0.12f, 0.42f, 0.34f, 0.15f));
            UiKit.Place(divider.rectTransform, new Vector2(0f, 0.5f), new Vector2(490f, 0f), new Vector2(3f, 640f));

            RectTransform Section(string name)
            {
                var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(panel.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(530f, 30f);
                rect.offsetMax = new Vector2(-40f, -30f);
                _sections.Add(rect.gameObject);
                return rect;
            }

            CameraSection(Section("Camera"));
            PlayersSection(Section("Players"));
            SoundSection(Section("Sound"));
            DifficultySection(Section("Difficulty"));
            LanguageSection(Section("Language"));
            AboutSection(Section("About"));
            ShowSection(0);
        }

        public void ShowSection(int index)
        {
            _section = index;
            for (int i = 0; i < _sections.Count; i++)
            {
                bool on = i == index;
                _sections[i].SetActive(on);
                _sectionButtons[i].color = on ? Look.Teal : new Color(1f, 1f, 1f, 0.0f);
                _sectionTexts[i].color = on ? Color.white : Look.Ink;
                _sectionTexts[i].font = on ? Look.Heavy : Look.Bold;
                _sectionButtons[i].transform.Find("Icon").GetComponent<Image>().color = on ? Color.white : Look.Teal;
            }
            RefreshSettings();
        }

        /// <summary>
        /// The calibration screen: the camera picture with both players' skeletons and their labels, three checks,
        /// and the buttons for the camera, the sides, the tracking, the model and the speed line.
        /// </summary>
        void CameraSection(RectTransform area)
        {
            _view = PlayersView.Create(area, new Vector2(640f, 480f));
            UiKit.Place(_view.Rect, new Vector2(0f, 1f), Vector2.zero, new Vector2(640f, 480f));

            string[] checks = { "Kamera vidi", "Praćenje tijela", "Cijelo tijelo u slici" };
            for (int i = 0; i < checks.Length; i++)
            {
                var dot = Look.Image(area, "Check", UiKit.Circle, Look.Green);
                UiKit.Place(dot.rectTransform, new Vector2(0f, 1f), new Vector2(680f, -10f - i * 62f), new Vector2(48f, 48f));
                var mark = Look.Image(dot.transform, "Mark", Look.Icon("check"), Color.white);
                UiKit.Fill(mark.rectTransform, 9f);
                _checkDots[i] = dot;
                _checkTexts[i] = Look.Text(area, checks[i], 28, Look.Ink, TextAnchor.MiddleLeft, false);
                UiKit.Place(_checkTexts[i].rectTransform, new Vector2(0f, 1f), new Vector2(742f, -10f - i * 62f), new Vector2(330f, 48f));
            }
            _calibrateNote = Look.Text(area, "", 23, new Color(0.25f, 0.42f, 0.38f), TextAnchor.UpperLeft, false);
            UiKit.Place(_calibrateNote.rectTransform, new Vector2(0f, 1f), new Vector2(680f, -200f), new Vector2(390f, 120f));

            var calibrate = Look.Pill(area, "KALIBRIRAJ", Look.Green, Calibrate, 32, Look.Icon("check"));
            Look.PlacePill(calibrate, new Vector2(0f, 1f), new Vector2(680f, -325f), new Vector2(390f, 86f));
            // Lite is faster, full a little more exact (see PoseTracker.PoseModel).
            _modelButton = Look.Pill(area, "MODEL", Color.white, ToggleModel, 22);
            Look.PlacePill(_modelButton, new Vector2(0f, 1f), new Vector2(680f, -422f), new Vector2(190f, 70f));
            _statsButton = Look.Pill(area, "BROJAČ", Color.white, () => { DebugOverlay.StatsEnabled = !DebugOverlay.StatsEnabled; RefreshSettings(); }, 22);
            Look.PlacePill(_statsButton, new Vector2(0f, 1f), new Vector2(880f, -422f), new Vector2(190f, 70f));

            _cameraButton = Look.Pill(area, "KAMERA", Color.white, NextCamera, 26, Look.Icon("camera"));
            Look.PlacePill(_cameraButton, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(330f, 90f));
            _sidesButton = Look.Pill(area, "LIJEVO-DESNO", Color.white, ToggleSides, 26);
            Look.PlacePill(_sidesButton, new Vector2(0f, 0f), new Vector2(345f, 0f), new Vector2(270f, 90f));
            // MediaPipe (two people) or Apple's body tracking (one person, iPhone only): MediaPipe is the default.
            _engineButton = Look.Pill(area, "PRAĆENJE", Color.white, ToggleEngine, 24);
            Look.PlacePill(_engineButton, new Vector2(0f, 0f), new Vector2(630f, 0f), new Vector2(280f, 90f));
            var info = Look.Pill(area, "PROVJERA", Color.white, () => Show(Page.Tracking), 24);
            Look.PlacePill(info, new Vector2(0f, 0f), new Vector2(925f, 0f), new Vector2(160f, 90f));
        }

        /// <summary>The tracking check: skeletons, speeds, recognised moves and the guided calibration.</summary>
        void BuildTracking(RectTransform page)
        {
            var title = Look.Text(page, "PROVJERA PRAĆENJA", 60, Look.Teal);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1000f, 80f));
            title.gameObject.AddComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.9f);
            Back(page);
            var panel = Look.Glass(page, "Tracking", 36f, 0.9f);
            var area = Look.PlaceGlass(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(1640f, 760f));
            page.gameObject.AddComponent<TrackingPage>().Build(area);
        }

        void PlayersSection(RectTransform area)
        {
            Heading(area, "Igrači", 0f);
            InfoTile(area, "person", "1 IGRAČ", "Stani na sredinu, 2–3 m od mobitela, i digni obje ruke.", new Vector2(0f, -100f));
            InfoTile(area, "people", "2 IGRAČA", "Stanite jedan pored drugoga, oko 1 m razmaka; svatko digne obje ruke. Igrač 1 je lijevo.", new Vector2(0f, -280f));
            // Who is who: each player picks a profile (name, character, records).
            _settingsP1 = Look.Pill(area, "IGRAČ 1", Color.white, () => { Profiles.NextFor(0); RefreshSettings(); }, 26, Look.Icon("person"));
            Look.PlacePill(_settingsP1, new Vector2(0f, 1f), new Vector2(0f, -470f), new Vector2(480f, 90f));
            _settingsP2 = Look.Pill(area, "IGRAČ 2", Color.white, () => { Profiles.NextFor(1); RefreshSettings(); }, 26, Look.Icon("person"));
            Look.PlacePill(_settingsP2, new Vector2(0f, 1f), new Vector2(500f, -470f), new Vector2(480f, 90f));
        }

        void SoundSection(RectTransform area)
        {
            Heading(area, "Zvuk i glazba", 0f);
            var music = Look.Pill(area, "GLAZBA", Color.white, () => { Prefs.Music = !Prefs.Music; ArcadeSfx.RefreshMusic(); RefreshSettings(); }, 32, Look.Icon("music"));
            Look.PlacePill(music, new Vector2(0f, 1f), new Vector2(0f, -110f), new Vector2(480f, 110f));
            _musicText = music.GetComponentInChildren<Text>();
            var sounds = Look.Pill(area, "ZVUKOVI", Color.white, () => { Prefs.Sounds = !Prefs.Sounds; RefreshSettings(); ArcadeSfx.Play(ArcadeSfx.Pop); }, 32, Look.Icon("sound"));
            Look.PlacePill(sounds, new Vector2(0f, 1f), new Vector2(0f, -250f), new Vector2(480f, 110f));
            _soundsText = sounds.GetComponentInChildren<Text>();
            // How far the pointer goes for a move of the right hand.
            Heading(area, "Pokazivač (desna ruka)", -400f);
            for (int level = 0; level < 4; level++)
            {
                int chosen = level;
                var button = Look.Pill(area, Prefs.PointerName(level), Look.Sky, () => { Prefs.PointerLevel = chosen; RefreshSettings(); }, 28);
                Look.PlacePill(button, new Vector2(0f, 1f), new Vector2(level * 250f, -490f), new Vector2(235f, 96f));
            }
            _pointerText = Look.Text(area, "", 26, Look.Ink, TextAnchor.UpperLeft, false);
            UiKit.Place(_pointerText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -615f), new Vector2(980f, 70f));
        }

        Text _pointerText;

        void DifficultySection(RectTransform area)
        {
            Heading(area, "Težina igara", 0f);
            for (int level = 0; level < 3; level++)
            {
                int chosen = level;
                var button = Look.Pill(area, Prefs.DifficultyName(level), level == 0 ? Look.Green : level == 1 ? Look.Yellow : Look.Coral,
                    () => { Prefs.Difficulty = chosen; RefreshSettings(); }, 34);
                Look.PlacePill(button, new Vector2(0f, 1f), new Vector2(level * 330f, -110f), new Vector2(310f, 110f));
            }
            _difficultyText = Look.Text(area, "", 28, Look.Ink, TextAnchor.UpperLeft, false);
            UiKit.Place(_difficultyText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -235f), new Vector2(980f, 110f));
            // The graphics: fewer pixels and shadows when the phone gets warm or slow.
            Heading(area, "Grafika", -350f);
            for (int level = 0; level < 3; level++)
            {
                int chosen = level;
                var button = Look.Pill(area, GraphicsLevel.Name(level), Look.Sky, () => { GraphicsLevel.Level = chosen; RefreshSettings(); }, 30);
                Look.PlacePill(button, new Vector2(0f, 1f), new Vector2(level * 330f, -440f), new Vector2(310f, 96f));
            }
            _graphicsText = Look.Text(area, "", 26, Look.Ink, TextAnchor.UpperLeft, false);
            UiKit.Place(_graphicsText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -550f), new Vector2(980f, 80f));
        }

        Text _graphicsText;

        void LanguageSection(RectTransform area)
        {
            Heading(area, "Jezik", 0f);
            var croatian = Look.Pill(area, "HRVATSKI", Look.Teal, () => { }, 34, Look.Icon("check"));
            Look.PlacePill(croatian, new Vector2(0f, 1f), new Vector2(0f, -110f), new Vector2(420f, 110f));
        }

        void AboutSection(RectTransform area)
        {
            Heading(area, "O igri", 0f);
            var text = Look.Text(area,
                "Pokret Arena: igre cijelim tijelom, samo s mobitelom i televizorom.\n" +
                "Kamera mobitela prati tvoje tijelo (MediaPipe), bez dodatnih uređaja.\n\n" +
                "Besplatni sadržaji: likovi Quaternius (CC0), nebo Poly Haven (CC0),\nslova Roboto (Apache 2.0). Zvukovi i glazba su napravljeni u kodu.\n\n" +
                $"Verzija {Application.version}",
                28, Look.Ink, TextAnchor.UpperLeft, false);
            UiKit.Place(text.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -100f), new Vector2(1000f, 500f));
        }

        static void Heading(RectTransform area, string text, float y)
        {
            var heading = Look.Text(area, text, 46, Look.Teal, TextAnchor.UpperLeft);
            UiKit.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, y), new Vector2(900f, 70f));
        }

        static RectTransform InfoTile(RectTransform area, string icon, string title, string line, Vector2 position)
        {
            var tile = Look.Image(area, title, Look.Round, new Color(0.9f, 0.97f, 0.94f, 0.95f), true);
            Look.Radius(tile, 26f);
            UiKit.Place(tile.rectTransform, new Vector2(0f, 1f), position, new Vector2(1000f, 160f));
            var badge = Look.Image(tile.transform, "Badge", UiKit.Circle, Look.Teal);
            UiKit.Place(badge.rectTransform, new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(100f, 100f));
            var mark = Look.Image(badge.transform, "Icon", Look.Icon(icon), Color.white);
            UiKit.Fill(mark.rectTransform, 20f);
            var name = Look.Text(tile.transform, title, 36, Look.Ink, TextAnchor.UpperLeft);
            UiKit.Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(150f, -22f), new Vector2(820f, 50f));
            var text = Look.Text(tile.transform, line, 26, new Color(0.25f, 0.42f, 0.38f), TextAnchor.UpperLeft, false);
            UiKit.Place(text.rectTransform, new Vector2(0f, 1f), new Vector2(150f, -74f), new Vector2(820f, 80f));
            return tile.rectTransform;
        }

        Button _settingsP1, _settingsP2;

        void RefreshSettings()
        {
            if (_settingsP1 != null) UiKit.SetText(_settingsP1, $"IGRAČ 1 (lijevo): {Profiles.Active(0).name} ▸");
            if (_settingsP2 != null) UiKit.SetText(_settingsP2, $"IGRAČ 2 (desno): {Profiles.Active(1).name} ▸");
            var tracker = PoseTracker.Instance;
            if (_cameraButton != null)
                UiKit.SetText(_cameraButton, tracker != null ? PoseTracker.Label(tracker.Choice) : "KAMERA");
            if (_engineButton != null)
                UiKit.SetText(_engineButton, tracker != null ? $"PRAĆENJE: {PoseTracker.EngineLabel(tracker.Preferred)}" : "PRAĆENJE");
            if (_modelButton != null)
                UiKit.SetText(_modelButton, tracker != null ? $"MODEL: {(tracker.Model == PoseTracker.PoseModel.Lite ? "LITE" : "FULL")}" : "MODEL");
            if (_statsButton != null) UiKit.SetText(_statsButton, DebugOverlay.StatsEnabled ? "BROJAČ: DA" : "BROJAČ: NE");
            if (_sidesButton != null)
                UiKit.SetText(_sidesButton, tracker != null && tracker.SwapSides ? "STRANE: OKRENUTE" : "STRANE: NORMALNO");
            if (_musicText != null) _musicText.text = Prefs.Music ? "GLAZBA: DA" : "GLAZBA: NE";
            if (_soundsText != null) _soundsText.text = Prefs.Sounds ? "ZVUKOVI: DA" : "ZVUKOVI: NE";
            if (_difficultyText != null)
                _difficultyText.text = $"Odabrano: {Prefs.DifficultyName(Prefs.Difficulty)}\n\n" +
                    (Prefs.Difficulty == 0 ? "Sporije i manje stvari odjednom. Dobro za djecu i za početak."
                    : Prefs.Difficulty == 2 ? "Brže i više stvari odjednom. Za one koji žele pravi trening."
                    : "Za većinu igrača.");
            if (_pointerText != null)
                _pointerText.text = $"Odabrano: {Prefs.PointerName(Prefs.PointerLevel)}. Desnom rukom pomičeš, stisni šaku za klik." +
                    (Prefs.PointerLevel >= 2 ? " Mali pokret ide daleko." : "");
            if (_graphicsText != null)
                _graphicsText.text = $"Odabrano: {GraphicsLevel.Name(GraphicsLevel.Level)}. " +
                    (GraphicsLevel.Level == 0 ? "Najbrže: bez sjena, manje piksela." : GraphicsLevel.Level == 2 ? "Najljepše: sve sjene i oštrina." : "Sjene samo za igrače.");
        }

        void Calibrate()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null)
            {
                tracker.ForgetOrientation();
                tracker.RecalibrateBones();
            }
            _calibrateUntil = Time.unscaledTime + 4f;
            ArcadeSfx.Play(ArcadeSfx.Go, 0.6f);
        }

        void NextCamera()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.NextCamera();
            RefreshSettings();
        }

        void ToggleEngine()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.SetEngine((PoseTracker.Engine)(((int)tracker.Preferred + 1) % 3));
            RefreshSettings();
        }

        void ToggleModel()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.SetModel(tracker.Model == PoseTracker.PoseModel.Lite ? PoseTracker.PoseModel.Full : PoseTracker.PoseModel.Lite);
            RefreshSettings();
        }

        void ToggleSides()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.SetSwapSides(!tracker.SwapSides);
            RefreshSettings();
        }

        void UpdateCameraCheck()
        {
            if (_section != 0 || _view == null) return;
            var tracker = PoseTracker.Instance;
            bool picture = tracker != null && (tracker.PreviewTexture != null || tracker.Simulated);
            bool body = tracker != null && (tracker.HasPose || tracker.HasSecond);
            bool Whole(float[] v) => v[0] > 0.5f && v[27] > 0.5f && v[28] > 0.5f;
            bool whole = body && (!tracker.HasPose || Whole(tracker.Visibility)) && (!tracker.HasSecond || Whole(tracker.Visibility2));
            bool[] ok = { picture, body, whole };
            for (int i = 0; i < 3; i++) _checkDots[i].color = ok[i] ? Look.Green : new Color(0.75f, 0.8f, 0.79f);

            // Left and right are checked here too: raising only the right hand fixes them.
            bool sides = tracker != null && tracker.HasPose && !tracker.Simulated && tracker.SidesUnchecked;
            if (sides && tracker.FixSidesFromRaisedRightHand()) ArcadeSfx.Play(ArcadeSfx.Go, 0.6f);
            bool calibrating = Time.unscaledTime < _calibrateUntil;
            for (int p = 0; p < 2 && tracker != null; p++)
            {
                var person = tracker.People.People[p];
                _view.SetState(p, person.Calibrated ? "izmjeren ✓" : "stani ravno…", person.Calibrated ? new Color(0.55f, 1f, 0.6f) : Color.white);
            }
            int players = tracker == null ? 0 : (tracker.HasPose ? 1 : 0) + (tracker.HasSecond ? 1 : 0);
            _calibrateNote.text = calibrating ? "Stanite ravno, ruke malo od tijela. Mjerim ruke i noge i tražim kako je okrenuta slika…"
                : sides ? "Igrač 1: digni samo DESNU ruku iznad glave, da provjerim lijevo i desno."
                : !picture ? "Kamera se pokreće…"
                : !body ? "Stanite ispred mobitela, 2–3 m daleko."
                : !whole ? "Odmaknite se malo: kamera treba vidjeti glavu i stopala."
                : players == 2 ? "Vidim dva igrača. Spremni ste!" : "Vidim jednog igrača. Spreman si! (Drugi može stati pored.)";
        }

        // ---------- Help ----------

        void BuildHelp(RectTransform page)
        {
            var title = Look.Text(page, "KAKO SE IGRA", 76, Look.Teal);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1000f, 90f));
            title.gameObject.AddComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.9f);
            Back(page);
            var steps = new[]
            {
                ("1", "Mobitel ispod televizora", "Položi ga vodoravno, stražnjom kamerom prema sobi."),
                ("2", "Slika na televizor", "Uključi zrcaljenje zaslona (AirPlay) na televizor."),
                ("3", "Odmakni se 2–3 metra", "Kamera te mora vidjeti cijelog, od glave do stopala."),
                ("4", "Biraj rukom", "Podigni otvorenu ruku i pokaži na gumb. Stisni šaku: to je klik."),
            };
            for (int i = 0; i < steps.Length; i++)
            {
                var (number, name, line) = steps[i];
                float x = (i % 2 == 0 ? -1f : 1f) * 400f, y = i < 2 ? 120f : -160f;
                var card = Look.Glass(page, name, 30f, 0.86f);
                Look.PlaceGlass(card, new Vector2(0.5f, 0.5f), new Vector2(x, y - 60f), new Vector2(760f, 240f));
                var circle = Look.Image(card.transform, "Number", UiKit.Circle, i % 2 == 0 ? Look.Orange : Look.TealBright);
                UiKit.Place(circle.rectTransform, new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(110f, 110f));
                var digit = Look.Text(circle.transform, number, 60, Color.white);
                UiKit.Fill(digit.rectTransform);
                var head = Look.Text(card.transform, name, 38, Look.Ink, TextAnchor.UpperLeft);
                UiKit.Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(170f, -46f), new Vector2(560f, 50f));
                var text = Look.Text(card.transform, line, 26, new Color(0.25f, 0.42f, 0.38f), TextAnchor.UpperLeft, false);
                UiKit.Place(text.rectTransform, new Vector2(0f, 1f), new Vector2(170f, -102f), new Vector2(560f, 100f));
            }
        }

        // ---------- Shared pieces ----------

        void StatusBar(Transform canvas)
        {
            var left = Look.Glass(canvas, "Status", 34f, 0.82f);
            Look.PlaceGlass(left, new Vector2(0f, 1f), new Vector2(40f, -28f), new Vector2(440f, 76f));
            Pair(left.transform, "camera", 22f, out _cameraDot, out _cameraState);
            Pair(left.transform, "person", 232f, out _playerDot, out _playerState);

            var right = Look.Glass(canvas, "Player", 34f, 0.82f);
            Look.PlaceGlass(right, new Vector2(1f, 1f), new Vector2(-40f, -28f), new Vector2(360f, 76f));
            var badge = Look.Image(right.transform, "Avatar", UiKit.Circle, Look.Teal);
            UiKit.Place(badge.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(58f, 58f));
            var icon = Look.Image(badge.transform, "Icon", Look.Icon("person"), Color.white);
            UiKit.Fill(icon.rectTransform, 10f);
            var name = Look.Text(right.transform, "IGRAČ", 26, Look.Ink, TextAnchor.MiddleLeft);
            UiKit.Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(82f, 0f), new Vector2(130f, 50f));
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 16;
            name.resizeTextMaxSize = 26;
            _statusName = name;
            var star = Look.Image(right.transform, "Star", Look.Icon("star"), Look.Yellow);
            UiKit.Place(star.rectTransform, new Vector2(0f, 0.5f), new Vector2(200f, 0f), new Vector2(40f, 40f));
            _level = Look.Text(right.transform, "", 28, Look.Orange, TextAnchor.MiddleLeft);
            UiKit.Place(_level.rectTransform, new Vector2(0f, 0.5f), new Vector2(244f, 0f), new Vector2(110f, 50f));
            RefreshStatus();
        }

        static void Pair(Transform parent, string icon, float x, out Image dot, out Text text)
        {
            var mark = Look.Image(parent, "Icon", Look.Icon(icon), Look.Teal);
            UiKit.Place(mark.rectTransform, new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(40f, 40f));
            text = Look.Text(parent, "", 26, Look.Ink, TextAnchor.MiddleLeft);
            UiKit.Place(text.rectTransform, new Vector2(0f, 0.5f), new Vector2(x + 50f, 0f), new Vector2(110f, 50f));
            dot = Look.Image(parent, "State", UiKit.Circle, Look.Green);
            UiKit.Place(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(x + 158f, 0f), new Vector2(30f, 30f));
            var check = Look.Image(dot.transform, "Check", Look.Icon("check"), Color.white);
            UiKit.Fill(check.rectTransform, 5f);
        }

        void RefreshStatus()
        {
            var tracker = PoseTracker.Instance;
            bool camera = tracker != null && (tracker.PreviewTexture != null || tracker.Simulated);
            bool player = tracker != null && tracker.HasPose;
            _cameraState.text = "Kamera";
            _playerState.text = "Igrač";
            _cameraDot.color = camera ? Look.Green : new Color(0.75f, 0.8f, 0.79f);
            _playerDot.color = player ? Look.Green : new Color(0.75f, 0.8f, 0.79f);
            _statusName.text = Profiles.Active(0).name;
            _level.text = $"Raz. {Profiles.Active(0).Level}";
        }

        void Back(Transform page)
        {
            var back = Look.Pill(page, "NATRAG", Color.white, () => Show(Page.Home), 30, Look.Icon("back"));
            Look.PlacePill(back, new Vector2(0f, 1f), new Vector2(40f, -130f), new Vector2(260f, 86f));
        }

        static Image GlassButton(Transform parent, string name, UnityEngine.Events.UnityAction action, Vector2 anchor, Vector2 position, Vector2 size, float radius = 30f, float opacity = 0.82f)
        {
            var glass = Look.Glass(parent, name, radius, opacity);
            Look.PlaceGlass(glass, anchor, position, size);
            glass.raycastTarget = true;
            var button = glass.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.75f);
            button.colors = colors;
            button.onClick.AddListener(action);
            return glass;
        }

        static Button RoundButton(Transform parent, string icon, UnityEngine.Events.UnityAction action, Vector2 position)
        {
            var button = Look.Pill(parent, "", Color.white, action, 10, null);
            Look.PlacePill(button, new Vector2(0.5f, 0.5f), position, new Vector2(110f, 110f));
            var mark = Look.Image(button.transform, "Icon", Look.Icon(icon), Look.Teal);
            UiKit.Place(mark.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 3f), new Vector2(56f, 56f));
            return button;
        }

        // ---------- Decoration ----------

        static Sprite _swoosh, _leaf;

        /// <summary>An orange brush stroke that sweeps under the logo.</summary>
        static Sprite Swoosh => _swoosh != null ? _swoosh : _swoosh = Look.Draw(256, p =>
        {
            // A brush stroke along a gentle smile, thin at the left end and fullest towards the right.
            float d = 9f;
            const int steps = 32;
            for (int i = 0; i < steps; i++)
            {
                float x0 = Mathf.Lerp(-0.95f, 0.95f, i / (float)steps), x1 = Mathf.Lerp(-0.95f, 0.95f, (i + 1f) / steps);
                var a = new Vector2(x0, 0.45f * x0 * x0 - 0.05f + x0 * 0.12f);
                var b = new Vector2(x1, 0.45f * x1 * x1 - 0.05f + x1 * 0.12f);
                float t = (i + 0.5f) / steps;
                float width = 0.075f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.8f)), 0.7f) + 0.004f;
                d = Mathf.Min(d, Look.Segment(p, a, b) - width);
            }
            return d;
        }, null);

        /// <summary>A palm frond: a curved middle rib with leaflets on both sides.</summary>
        static Sprite Leaf => _leaf != null ? _leaf : _leaf = Look.Draw(256, p =>
        {
            Vector2 Spine(float t) => new Vector2(-0.95f + t * 1.8f, -0.9f + t * 1.6f - t * t * 0.55f);
            float d = 9f;
            const int steps = 22;
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps, t1 = (i + 1f) / steps;
                Vector2 a = Spine(t0), b = Spine(t1);
                d = Mathf.Min(d, Look.Segment(p, a, b) - Mathf.Lerp(0.03f, 0.008f, t0));
                Vector2 along = (b - a).normalized, across = new Vector2(-along.y, along.x);
                float length = 0.5f * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.12f, 1f, t0));
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector2 tip = a + (across * side + along * 0.9f).normalized * length;
                    d = Mathf.Min(d, Look.Segment(p, a, tip) - Mathf.Lerp(0.045f, 0.005f, Vector2.Distance(p, a) / Mathf.Max(length, 0.01f)));
                }
            }
            return d;
        }, null);

        static void Leaves(Transform canvas)
        {
            var corners = new[]
            {
                // The frond grows from its lower left corner; turned so that it grows out of the screen's corner.
                (new Vector2(0f, 1f), new Vector2(150f, -150f), 270f, 460f, new Color(0.18f, 0.5f, 0.3f)),
                (new Vector2(0f, 1f), new Vector2(60f, -290f), 300f, 380f, new Color(0.3f, 0.62f, 0.34f)),
                (new Vector2(1f, 1f), new Vector2(-160f, -150f), 180f, 480f, new Color(0.2f, 0.52f, 0.32f)),
                (new Vector2(0f, 0f), new Vector2(150f, 140f), 0f, 420f, new Color(0.22f, 0.55f, 0.3f)),
                (new Vector2(1f, 0f), new Vector2(-150f, 150f), 90f, 440f, new Color(0.28f, 0.6f, 0.33f)),
                (new Vector2(1f, 0f), new Vector2(-40f, 260f), 120f, 320f, new Color(0.18f, 0.48f, 0.28f)),
            };
            foreach (var (anchor, offset, angle, size, color) in corners)
            {
                var leaf = Look.Image(canvas, "Leaf", Leaf, color);
                UiKit.Place(leaf.rectTransform, anchor, offset, new Vector2(size, size));
                leaf.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                leaf.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
                leaf.gameObject.AddComponent<Sway>().amount = 2.5f;
            }
        }
    }

    /// <summary>Rocks a decoration gently, like a leaf in the wind.</summary>
    public sealed class Sway : MonoBehaviour
    {
        public float amount = 2f;
        float _base, _phase;

        void Start()
        {
            _base = transform.localEulerAngles.z;
            _phase = Random.value * 10f;
        }

        void Update() => transform.localRotation = Quaternion.Euler(0f, 0f, _base + Mathf.Sin(Time.time * 0.8f + _phase) * amount);
    }
}
