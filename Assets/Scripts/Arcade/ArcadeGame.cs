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
        protected virtual ArcadeStage.Theme Theme => ArcadeStage.Theme.Default;
        protected virtual Color Accent => Neon.Cyan;
        protected virtual Color[] HandColors => new[] { Neon.Cyan, Neon.Magenta };
        /// <summary>How many people the tracking looks for in this game.</summary>
        protected virtual int People => 1;
        /// <summary>The key under which the best score is kept.</summary>
        protected virtual string BestKey => "best." + SceneManager.GetActiveScene().name;

        protected ArcadeStage Stage { get; private set; }
        protected BodySpace Body { get; private set; }
        protected NeonAvatar Avatar { get; private set; }
        protected Phase Current { get; private set; } = Phase.Ready;
        protected int Score { get; private set; }
        protected int Combo { get; private set; }
        protected int BestCombo { get; private set; }
        protected float TimeLeft { get; private set; }
        /// <summary>Seconds of play in this round; stops while paused.</summary>
        protected float PlayTime { get; private set; }
        protected bool Paused { get; private set; }

        /// <summary>For tests: starts the countdown without waiting for the player.</summary>
        public static bool AutoStart { get; set; }
        /// <summary>For tests: a shorter round.</summary>
        public static float? RoundOverride { get; set; }
        public bool Finished => Current == Phase.Results;
        public int FinalScore => Score;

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
            if (PoseTracker.Instance != null) PoseTracker.Instance.MaxPeople = People;
            Stage = ArcadeStage.Build(Theme);
            _cameraHome = Stage.View.transform.position;
            Avatar = new GameObject("Player").AddComponent<NeonAvatar>();
            Avatar.handColors = HandColors;
            ArcadeSfx.PlayMusic(0.4f);
            BuildScreen();
            Build();
            ShowReady();
        }

        /// <summary>Makes the game's own objects, once.</summary>
        protected virtual void Build() { }
        protected abstract void OnRoundStart();
        protected abstract void OnPlay(float dt);
        protected virtual void OnRoundEnd() { }
        /// <summary>Runs every frame in every phase, for things that move all the time.</summary>
        protected virtual void OnAnyFrame(float dt) { }
        /// <summary>The big line and the small line of the results, split by '|'; null for the score and the best score.</summary>
        protected virtual string ResultText(bool record, int best) => null;
        /// <summary>For games with their own score display.</summary>
        protected void ShowScorePanel(bool show) => _scorePanel.SetActive(show);
        protected Transform ScreenRoot => _canvas.transform;

        void BuildScreen()
        {
            _canvas = UiKit.Canvas("Game Screen", 20, transform);
            var root = _canvas.transform;

            _flash = UiKit.Panel(root, "Flash", new Color(1f, 1f, 1f, 0f), false);
            UiKit.Fill(_flash.rectTransform);

            _hud = new GameObject("HUD", typeof(RectTransform)).GetComponent<RectTransform>();
            _hud.SetParent(root, false);
            UiKit.Fill(_hud);
            var scorePanel = UiKit.Panel(_hud, "Score Panel", new Color(0.02f, 0.02f, 0.08f, 0.72f));
            _scorePanel = scorePanel.gameObject;
            UiKit.Place(scorePanel.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -36f), new Vector2(420f, 150f));
            var scoreTitle = UiKit.Label(scorePanel.transform, "BODOVI", 28, Accent, TextAnchor.UpperLeft);
            UiKit.Place(scoreTitle.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -14f), new Vector2(360f, 40f));
            _score = UiKit.Label(scorePanel.transform, "0", 86, Color.white, TextAnchor.UpperLeft);
            UiKit.Place(_score.rectTransform, new Vector2(0f, 1f), new Vector2(28f, -44f), new Vector2(380f, 100f));
            _combo = UiKit.Label(_hud, "", 46, Neon.Yellow, TextAnchor.UpperLeft);
            UiKit.Place(_combo.rectTransform, new Vector2(0f, 1f), new Vector2(50f, -196f), new Vector2(500f, 60f));

            var timerPanel = UiKit.Panel(_hud, "Timer Panel", new Color(0.02f, 0.02f, 0.08f, 0.72f));
            UiKit.Place(timerPanel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(240f, 120f));
            _timer = UiKit.Label(timerPanel.transform, "60", 80, Color.white);
            UiKit.Fill(_timer.rectTransform);

            var menu = UiKit.Button(_hud, "IZBORNIK", new Color(0.08f, 0.06f, 0.2f, 0.85f), ToMenu, 30);
            UiKit.Place((RectTransform)menu.transform, new Vector2(1f, 1f), new Vector2(-40f, -36f), new Vector2(240f, 90f));

            _banner = UiKit.Label(root, "", 120, Color.white);
            UiKit.Place(_banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 180f), new Vector2(1800f, 200f));
            _countdown = UiKit.Label(root, "", 260, Color.white);
            UiKit.Place(_countdown.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(800f, 320f));
            _pause = UiKit.Label(root, "", 64, Color.white);
            UiKit.Place(_pause.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1600f, 200f));

            // The start card: what to do, and that the game starts by itself when the player is seen.
            var card = UiKit.Panel(root, "Start Card", new Color(0.03f, 0.02f, 0.1f, 0.88f));
            _card = card.rectTransform;
            UiKit.Place(_card, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1240f, 620f));
            var title = UiKit.Label(_card, Title, 96, Accent);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(1180f, 120f));
            var how = UiKit.Label(_card, HowTo, 40, Color.white, TextAnchor.UpperCenter, false);
            UiKit.Place(how.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(1100f, 220f));
            _readyStatus = UiKit.Label(_card, "", 44, Neon.Yellow);
            UiKit.Place(_readyStatus.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1180f, 70f));
            var start = UiKit.Button(_card, "KRENI", Neon.Lime, StartCountdown, 54);
            UiKit.Place((RectTransform)start.transform, new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(420f, 110f));

            var results = UiKit.Panel(root, "Results", new Color(0.03f, 0.02f, 0.1f, 0.9f));
            _results = results.rectTransform;
            UiKit.Place(_results, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(1100f, 700f));
            var over = UiKit.Label(_results, "KRAJ RUNDE", 64, Accent);
            UiKit.Place(over.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(1000f, 90f));
            _resultScore = UiKit.Label(_results, "", 150, Color.white);
            UiKit.Place(_resultScore.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(1000f, 180f));
            _resultBest = UiKit.Label(_results, "", 42, Neon.Yellow);
            UiKit.Place(_resultBest.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -320f), new Vector2(1000f, 120f));
            var again = UiKit.Button(_results, "IGRAJ PONOVO", Neon.Lime, () => { HideResults(); StartCountdown(); }, 48);
            UiKit.Place((RectTransform)again.transform, new Vector2(0.5f, 0f), new Vector2(-250f, 50f), new Vector2(460f, 150f));
            var back = UiKit.Button(_results, "IZBORNIK", new Color(0.15f, 0.12f, 0.35f, 0.95f), ToMenu, 48);
            UiKit.Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(250f, 50f), new Vector2(460f, 150f));
            _results.gameObject.SetActive(false);
        }

        void ShowReady()
        {
            Current = Phase.Ready;
            _readySince = Time.unscaledTime;
            _card.gameObject.SetActive(true);
            _hud.gameObject.SetActive(false);
            SetCursor(true);
        }

        void StartCountdown()
        {
            if (Current == Phase.Countdown || Current == Phase.Play) return;
            Current = Phase.Countdown;
            _card.gameObject.SetActive(false);
            _results.gameObject.SetActive(false);
            _hud.gameObject.SetActive(true);
            _countdownLeft = 3f;
            _lastCount = 4;
            Score = 0;
            Combo = 0;
            BestCombo = 0;
            TimeLeft = RoundOverride ?? RoundSeconds;
            PlayTime = 0f;
            Paused = false;
            RefreshHud();
            SetCursor(false);
            OnRoundStart();
        }

        void HideResults() => _results.gameObject.SetActive(false);

        static void ToMenu() => SceneManager.LoadScene("MainMenu");

        protected void SetCursor(bool active)
        {
            if (HandCursor.Instance != null) HandCursor.Instance.Active = active;
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            OnAnyFrame(dt);
            UpdatePopups(dt);
            UpdateEffects(dt);

            bool seen = Body.Visible;
            _visibleFor = seen ? _visibleFor + dt : 0f;
            _hiddenFor = seen ? 0f : _hiddenFor + dt;

            switch (Current)
            {
                case Phase.Ready:
                    _readyStatus.text = seen
                        ? $"Vidim te! Počinjem za {Mathf.Max(0f, 2f - _visibleFor):0.0} s"
                        : "Stani 2–3 metra od mobitela, da te kamera vidi cijelog";
                    if ((seen && _visibleFor > 2f) || AutoStart) StartCountdown();
                    else if (Time.unscaledTime - _readySince > 1f && TappedAnywhere()) StartCountdown();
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
                        ShowBanner("KRENI!", Neon.Lime, 0.8f);
                        if (Avatar != null) Avatar.ClearTrails();
                    }
                    break;
                case Phase.Play:
                    // When the player leaves, the game waits for them.
                    if (!Paused && _hiddenFor > 1.5f && !AutoStart) Paused = true;
                    if (Paused && _visibleFor > 0.6f) Paused = false;
                    _pause.text = Paused ? "Vrati se ispred kamere" : "";
                    if (Paused) break;
                    PlayTime += dt;
                    TimeLeft -= dt;
                    OnPlay(dt);
                    if (TimeLeft <= 0f) FinishRound();
                    RefreshHud();
                    break;
            }
        }

        static bool TappedAnywhere() => Input.GetMouseButtonDown(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began);

        protected void FinishRound()
        {
            if (Current != Phase.Play) return;
            Current = Phase.Results;
            TimeLeft = 0f;
            OnRoundEnd();
            int best = PlayerPrefs.GetInt(BestKey, 0);
            bool record = Score > best;
            if (record)
            {
                PlayerPrefs.SetInt(BestKey, Score);
                PlayerPrefs.Save();
            }
            _resultScore.text = Score.ToString();
            _resultBest.text = record ? "NOVI REKORD!" : $"Rekord: {best}";
            if (BestCombo > 1) _resultBest.text += $"\nNajveći niz: {BestCombo}";
            string custom = ResultText(record, best);
            if (custom != null)
            {
                var parts = custom.Split('|');
                _resultScore.text = parts[0];
                _resultBest.text = parts.Length > 1 ? parts[1] : "";
                _resultScore.fontSize = parts[0].Length > 6 ? 96 : 150;
            }
            _results.gameObject.SetActive(true);
            _hud.gameObject.SetActive(false);
            _pause.text = "";
            SetCursor(true);
            ArcadeSfx.Play(ArcadeSfx.End, 0.8f);
            Stage.Flash(1f);
            FileLog.Write($"[Arcade] {GetType().Name} round finished: score {Score}, best combo {BestCombo}");
        }

        void RefreshHud()
        {
            _score.text = Score.ToString();
            _timer.text = Mathf.CeilToInt(Mathf.Max(TimeLeft, 0f)).ToString();
            _timer.color = TimeLeft < 10f ? Neon.Orange : Color.white;
            _combo.text = Combo > 1 ? $"NIZ x{Combo}" : "";
        }

        /// <summary>Adds points and shows them where they were won.</summary>
        protected void AddScore(int points, Vector3 world, Color color, string text = null)
        {
            Score = Mathf.Max(0, Score + points);
            Popup(text ?? (points >= 0 ? $"+{points}" : points.ToString()), world, color, points >= 0 ? 70 : 64);
        }

        /// <summary>Adds points without a pop-up.</summary>
        protected void AddPoints(int points) => Score = Mathf.Max(0, Score + points);

        protected void AddCombo()
        {
            Combo++;
            BestCombo = Mathf.Max(BestCombo, Combo);
        }

        protected void BreakCombo() => Combo = 0;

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
            var label = UiKit.Label(_canvas.transform, "", size, color);
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0.05f, 0.85f);
            outline.effectDistance = new Vector2(3f, -3f);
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
    }
}
