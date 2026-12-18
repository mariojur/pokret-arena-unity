using System.Collections.Generic;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PokretArena.Game
{
    /// <summary>
    /// Penalties with the player in goal. A kicker takes ten shots that get faster, higher and more curved.
    /// The player saves them with their own body through <see cref="KeeperRig"/>.
    /// </summary>
    public sealed class PenaltyGame : MonoBehaviour
    {
        const int ShotCount = 10;
        const float RunSpeed = 3.4f, BallRadius = 0.11f, GoalHalfWidth = 3.66f, GoalHeight = 2.44f;
        const float CalibrationTime = 1f, SkipOfferTime = 8f, ReadyTime = 1.8f, ResultTime = 2.4f;

        enum Phase { Calibrate, Ready, RunUp, Flight, Result, Done }

        struct Shot
        {
            public Vector3 target;
            public float time, curve, loft;
        }

        [SerializeField] Animator kicker;
        [SerializeField] KeeperRig keeper;
        [SerializeField] Transform ball, crowd;
        [SerializeField] Camera view;
        [SerializeField] Vector3 ballSpot, kickSpot, runStart;
        [SerializeField] float kickContact = 0.5f;
        [SerializeField] string menuScene = "MainMenu";

        public static PenaltyGame Instance { get; private set; }

        readonly List<bool> _results = new List<bool>();
        Phase _phase;
        float _phaseTime, _calibrated, _crowdJump, _crowdTime;
        /// <summary>0: stand where the camera sees you, 1: raise the right hand, 2: lower it.</summary>
        int _calibrationStep;
        int _shotIndex;
        Shot _shot;
        Vector3 _ballVelocity, _cameraHome;
        bool _ballFree, _saved, _decided;
        string _kickerState;
        System.Random _random;
        PoseSimulator _simulator;

        // Screen
        Text _score, _message, _shotLabel, _calibrationText, _calibrationTitle, _resultTitle, _resultText;
        Button _skip;
        Image _calibrationBar;
        RectTransform _calibrationPanel, _resultPanel;
        Image[] _dots;
        RawImage _preview;
        float _messageUntil;

        public void Assign(Animator kickerAnimator, KeeperRig keeperRig, Transform ballTransform, Transform crowdTransform, Camera camera,
            Vector3 spot, Vector3 kick, Vector3 start, float contact)
        {
            kicker = kickerAnimator;
            keeper = keeperRig;
            ball = ballTransform;
            crowd = crowdTransform;
            view = camera;
            ballSpot = spot;
            kickSpot = kick;
            runStart = start;
            kickContact = contact;
        }

        public Vector3 BallPosition => ball.position;

        void Awake() => Instance = this;

        void Start()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            DebugOverlay.Ensure();
            Sfx.StartAmbience(0.35f);
            _cameraHome = view.transform.position;
            if (PoseTracker.Instance != null && PoseTracker.Instance.Simulated)
                {
                _simulator = PoseTracker.Instance.gameObject.GetComponent<PoseSimulator>();
                if (_simulator == null) _simulator = PoseTracker.Instance.gameObject.AddComponent<PoseSimulator>();
            }
            BuildScreen();
            Restart(true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Restart(bool calibrate)
        {
            _random = new System.Random();
            _results.Clear();
            _shotIndex = 0;
            _resultPanel.gameObject.SetActive(false);
            UpdateScore();
            if (calibrate && !keeper.Calibrated) Enter(Phase.Calibrate);
            else Enter(Phase.Ready);
        }

        void Enter(Phase phase)
        {
            _phase = phase;
            _phaseTime = 0f;
            _calibrationPanel.gameObject.SetActive(phase == Phase.Calibrate);
            if (phase == Phase.Calibrate)
            {
                _calibrationStep = 0;
                _calibrated = 0f;
                _skip.gameObject.SetActive(false);
            }
            if (HandCursor.Instance != null) HandCursor.Instance.Active = phase == Phase.Calibrate || phase == Phase.Done;

            switch (phase)
            {
                case Phase.Ready:
                    _ballFree = _saved = _decided = false;
                    ball.SetPositionAndRotation(ballSpot, Quaternion.identity);
                    kicker.transform.position = runStart;
                    PlayKicker("Idle", 0f);
                    _shot = MakeShot(_shotIndex);
                    _shotLabel.text = $"UDARAC {_shotIndex + 1} / {ShotCount}";
                    ShowMessage(_shotIndex == 0 ? "SPREMI SE!" : $"UDARAC {_shotIndex + 1}", Color.white, ReadyTime - 0.3f);
                    break;
                case Phase.RunUp:
                    Sfx.Play(Sfx.Whistle, 0.6f);
                    PlayKicker("Jog", 0.15f);
                    break;
                case Phase.Done:
                    ShowResults();
                    break;
            }
        }

        void Update()
        {
            _phaseTime += Time.deltaTime;
            switch (_phase)
            {
                case Phase.Calibrate: UpdateCalibration(); break;
                case Phase.Ready:
                    if (_phaseTime >= ReadyTime) Enter(Phase.RunUp);
                    break;
                case Phase.RunUp: UpdateRunUp(); break;
                case Phase.Flight: UpdateFlight(); break;
                case Phase.Result:
                    MoveFreeBall();
                    if (_phaseTime >= ResultTime)
                    {
                        _shotIndex++;
                        Enter(_shotIndex >= ShotCount ? Phase.Done : Phase.Ready);
                    }
                    break;
                case Phase.Done: MoveFreeBall(); break;
            }

            keeper.LookTarget = ball.position;
            UpdateCrowd();
            UpdateCamera();
            if (_simulator != null) Simulate();
            if (_message.enabled && Time.time > _messageUntil) _message.enabled = false;
            CameraPreview.Show(_preview, PoseTracker.Instance);
            _preview.transform.parent.gameObject.SetActive(_phase == Phase.Calibrate && _preview.enabled);
        }

        /// <summary>
        /// Waits until the camera sees the player, then asks for the right hand to find out whether the picture is a
        /// mirror image. It never blocks the game: after a while, or with a tap, the player can start anyway.
        /// </summary>
        void UpdateCalibration()
        {
            var tracker = PoseTracker.Instance;
            bool pose = tracker != null && tracker.HasPose;
            bool head = false, body = false, legs = false;
            if (pose)
            {
                var v = tracker.Visibility;
                head = v[0] > 0.5f;
                body = Mathf.Min(Mathf.Min(v[11], v[12]), Mathf.Min(v[23], v[24])) > 0.5f;
                legs = Mathf.Min(v[27], v[28]) > 0.5f;
            }

            if (_phaseTime > SkipOfferTime && !_skip.gameObject.activeSelf) _skip.gameObject.SetActive(true);
            if (Input.GetMouseButtonDown(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began))
            {
                // A tap anywhere starts the game; the skip button handles itself.
                if (_phaseTime > 0.5f) FinishCalibration();
                return;
            }

            string Tick(bool ok, string part) => ok ? $"<color=#C6EE1F>{part.ToUpper()}  OK</color>" : $"<color=#FFFFFF77>{part.ToUpper()}  ?</color>";
            switch (_calibrationStep)
            {
                case 0:
                    _calibrationTitle.text = "Stani tako da te kamera vidi cijelog";
                    bool ready = head && body;
                    _calibrated = ready ? _calibrated + Time.deltaTime : Mathf.Max(0f, _calibrated - Time.deltaTime);
                    SetBar(_calibrated / CalibrationTime * 0.5f);
                    _calibrationText.text = pose
                        ? $"{Tick(head, "Glava")}     {Tick(body, "Tijelo")}     {Tick(legs, "Noge")}"
                        : tracker != null ? tracker.Status : "Nema kamere";
                    if (_calibrated >= CalibrationTime)
                    {
                        keeper.Calibrate();
                        Sfx.Play(Sfx.Click, 0.8f);
                        _calibrationStep = 1;
                        _calibrated = 0f;
                    }
                    break;
                case 1:
                    _calibrationTitle.text = "Podigni DESNU ruku iznad glave";
                    SetBar(0.5f + Mathf.Min(_calibrated, 1f) * 0.25f);
                    _calibrationText.text = pose ? "Desnu ruku gore!" : "Ne vidim te, vrati se ispred kamere";
                    if (pose && tracker.FixSidesFromRaisedRightHand())
                    {
                        Sfx.Play(Sfx.Click, 0.8f);
                        _calibrationStep = 2;
                        _calibrated = 0f;
                    }
                    break;
                default:
                    _calibrationTitle.text = "Super! Spusti ruku i stani u sredinu";
                    _calibrated += Time.deltaTime;
                    SetBar(0.75f + Mathf.Min(_calibrated / 1.2f, 1f) * 0.25f);
                    _calibrationText.text = "Krećemo…";
                    if (_calibrated >= 1.2f) FinishCalibration();
                    break;
            }
        }

        /// <summary>Shows calibration progress by the width of the bar, 0 to 1.</summary>
        void SetBar(float amount)
        {
            var rect = _calibrationBar.rectTransform;
            rect.anchorMax = new Vector2(Mathf.Clamp01(amount), 1f);
            rect.gameObject.SetActive(amount > 0.03f);
        }

        void FinishCalibration()
        {
            if (_phase != Phase.Calibrate) return;
            // Standing height and the middle of the goal are measured again, now that the hands are down.
            keeper.Calibrate();
            Sfx.Play(Sfx.Click, 0.8f);
            Enter(Phase.Ready);
        }

        void UpdateRunUp()
        {
            float runTime = Vector3.Distance(runStart, kickSpot) / RunSpeed;
            kicker.transform.position = Vector3.Lerp(runStart, kickSpot, _phaseTime / runTime);
            if (_phaseTime >= runTime) PlayKicker("Kick", 0.12f);
            if (_phaseTime >= runTime + kickContact)
            {
                Sfx.Play(Sfx.Kick, 1f, 0.95f + (float)_random.NextDouble() * 0.1f);
                Enter(Phase.Flight);
            }
        }

        void UpdateFlight()
        {
            float s = _phaseTime / _shot.time;
            Vector3 previous = ball.position;
            Vector3 next = ShotPosition(Mathf.Min(s, 1f));
            if (s > 1f)
            {
                // Past the goal line the ball keeps its speed.
                Vector3 speed = (ShotPosition(1f) - ShotPosition(0.98f)) / (0.02f * _shot.time);
                next = ShotPosition(1f) + speed * (_phaseTime - _shot.time);
            }
            ball.position = next;
            ball.Rotate(new Vector3(900f, 0f, 260f) * Time.deltaTime, Space.World);

            if (keeper.Weight > 0.2f && keeper.Touches(previous, next, BallRadius, out Vector3 contact))
            {
                // Saved: the ball bounces away from the part of the keeper that touched it.
                Vector3 incoming = (next - previous) / Mathf.Max(Time.deltaTime, 0.001f);
                Vector3 normal = (next - contact).normalized;
                if (Vector3.Dot(normal, incoming) > 0f) normal = -incoming.normalized;
                _ballVelocity = Vector3.Reflect(incoming, normal) * 0.4f + Vector3.up * 2.5f;
                if (_ballVelocity.z > -2f) _ballVelocity.z = -2f - Mathf.Abs(_ballVelocity.z);
                ball.position = contact + normal * (BallRadius + 0.2f);
                Decide(true);
                return;
            }

            if (next.z >= 0f && previous.z < 0f)
            {
                bool inside = Mathf.Abs(next.x) < GoalHalfWidth - BallRadius && next.y < GoalHeight - BallRadius;
                _ballVelocity = (next - previous) / Mathf.Max(Time.deltaTime, 0.001f);
                Decide(!inside);
            }
        }

        void Decide(bool saved)
        {
            if (_decided) return;
            _decided = true;
            _saved = saved;
            _ballFree = true;
            _results.Add(saved);
            UpdateScore();
            if (saved)
            {
                ShowMessage(Random.value < 0.5f ? "OBRANA!" : "SJAJNO!", UiKit.Lime, ResultTime - 0.2f);
                Sfx.Play(Sfx.Cheer, 0.9f);
                _crowdJump = 1f;
            }
            else
            {
                ShowMessage("GOL!", UiKit.Red, ResultTime - 0.2f);
                Sfx.Play(Sfx.Net, 0.8f);
                Sfx.Play(Sfx.Groan, 0.7f);
                _crowdJump = 0.25f;
            }
            _crowdTime = 0f;
            Enter(Phase.Result);
        }

        /// <summary>Lets the ball fly on after a save or a goal, with gravity, bounces and the net.</summary>
        void MoveFreeBall()
        {
            if (!_ballFree) return;
            float dt = Time.deltaTime;
            _ballVelocity += Vector3.down * 9.81f * dt;
            Vector3 p = ball.position + _ballVelocity * dt;
            if (p.y < BallRadius)
            {
                p.y = BallRadius;
                _ballVelocity.y = -_ballVelocity.y * 0.5f;
                _ballVelocity.x *= 0.8f;
                _ballVelocity.z *= 0.8f;
            }
            // The net stops the ball inside the goal.
            if (!_saved && p.z > 1.3f && Mathf.Abs(p.x) < GoalHalfWidth)
            {
                p.z = 1.3f;
                _ballVelocity.z = -_ballVelocity.z * 0.15f;
                _ballVelocity.x *= 0.3f;
                _ballVelocity.y *= 0.3f;
            }
            ball.position = p;
            ball.Rotate(_ballVelocity * (360f * dt), Space.World);
        }

        Shot MakeShot(int index)
        {
            float d = index / (float)(ShotCount - 1);
            float Range(float min, float max) => Mathf.Lerp(min, max, (float)_random.NextDouble());
            float side = _random.NextDouble() < 0.5 ? -1f : 1f;
            return new Shot
            {
                target = new Vector3(side * Range(0.4f, Mathf.Lerp(1.7f, 3.25f, d)), Range(0.3f, Mathf.Lerp(1.5f, 2.15f, d)), 0f),
                time = Mathf.Lerp(1.2f, 0.62f, d) * Range(0.95f, 1.05f),
                curve = Range(-1f, 1f) * Mathf.Lerp(0f, 1.3f, d),
                loft = Mathf.Lerp(0.6f, 0.25f, d),
            };
        }

        Vector3 ShotPosition(float s) =>
            Vector3.Lerp(ballSpot, _shot.target, s) + Vector3.up * (_shot.loft * 4f * s * (1f - s)) + Vector3.right * (_shot.curve * Mathf.Sin(Mathf.PI * s));

        void PlayKicker(string state, float blend)
        {
            if (_kickerState == state) return;
            _kickerState = state;
            if (blend <= 0f) kicker.Play(state, 0, 0f);
            else kicker.CrossFadeInFixedTime(state, blend, 0, 0f);
        }

        void UpdateCrowd()
        {
            if (crowd == null) return;
            _crowdTime += Time.deltaTime;
            float bounce = _crowdJump * Mathf.Exp(-_crowdTime * 0.9f) * Mathf.Abs(Mathf.Sin(_crowdTime * 11f)) * 0.22f;
            crowd.localPosition = Vector3.up * bounce;
        }

        void UpdateCamera()
        {
            // The camera follows the keeper a little to the side.
            Vector3 target = _cameraHome + Vector3.right * (keeper.transform.position.x * 0.25f);
            view.transform.position = Vector3.Lerp(view.transform.position, target, 1f - Mathf.Exp(-Time.deltaTime / 0.3f));
        }

        /// <summary>Without a camera, a simulated keeper moves towards the ball, so the game can be tested and filmed.</summary>
        void Simulate()
        {
            if (_phase == Phase.Calibrate)
            {
                // The player's right arm points up and a little to their right (-x).
                _simulator.RightReach = _calibrationStep == 1 ? new Vector3(-0.25f, 1f, -0.1f).normalized : (Vector3?)null;
                _simulator.LeftReach = null;
                return;
            }
            float goalX = 0f;
            Vector3? reach = null;
            if (_phase == Phase.Flight || _phase == Phase.RunUp)
            {
                // Reaches the shot about two times out of three.
                bool good = (_shotIndex * 7 + 3) % 3 != 0;
                goalX = good ? Mathf.Clamp(_shot.target.x * 0.75f, -2.4f, 2.4f) : -_shot.target.x * 0.3f;
                if (_phase == Phase.Flight)
                {
                    Vector3 shoulder = _shot.target.x < 0f ? keeper.RightShoulder : keeper.LeftShoulder;
                    reach = (ShotPosition(Mathf.Clamp01(_phaseTime / _shot.time + 0.15f)) - shoulder).normalized;
                }
            }
            // The simulated torso is 0.48 m, so a step moves the keeper about StepGain metres per metre.
            float keeperPerStep = keeper.StepGain * 0.5f / 0.48f;
            _simulator.BodyX = Mathf.MoveTowards(_simulator.BodyX, goalX / keeperPerStep, Time.deltaTime * 1.6f);
            bool high = _phase == Phase.Flight && _shot.target.y > 1.6f;
            _simulator.Lift = high ? 0.2f : 0f;
            _simulator.LeftReach = reach.HasValue && _shot.target.x >= 0f ? reach : null;
            _simulator.RightReach = reach.HasValue && _shot.target.x < 0f ? reach : null;
        }

        /// <summary>Starts a phase at a chosen moment. For tests that film the game.</summary>
        public void SkipCalibration()
        {
            if (_phase != Phase.Calibrate) return;
            FinishCalibration();
        }

        // Screen

        void BuildScreen()
        {
            var canvas = UiKit.Canvas("Game Screen", 10, transform).transform;

            var scorePanel = UiKit.Panel(canvas, "Score", UiKit.Navy);
            UiKit.Place(scorePanel.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -36f), new Vector2(430f, 150f));
            _score = UiKit.Label(scorePanel.transform, "", 54, Color.white, TextAnchor.MiddleLeft);
            UiKit.Fill(_score.rectTransform, 26f);
            _score.rectTransform.offsetMin = new Vector2(30f, 50f);
            _shotLabel = UiKit.Label(scorePanel.transform, "", 30, UiKit.Lime, TextAnchor.LowerLeft, false);
            UiKit.Fill(_shotLabel.rectTransform, 22f);
            _shotLabel.rectTransform.offsetMin = new Vector2(30f, 18f);

            var dotBar = UiKit.Panel(canvas, "Shots", UiKit.Navy);
            UiKit.Place(dotBar.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(ShotCount * 60f + 40f, 80f));
            _dots = new Image[ShotCount];
            for (int i = 0; i < ShotCount; i++)
            {
                var dot = UiKit.Panel(dotBar.transform, "Dot", new Color(1f, 1f, 1f, 0.25f), false);
                dot.sprite = UiKit.Circle;
                UiKit.Place(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(30f + i * 60f, 0f), new Vector2(38f, 38f));
                dot.rectTransform.pivot = new Vector2(0f, 0.5f);
                _dots[i] = dot;
            }

            var menu = UiKit.Button(canvas, "IZBORNIK", UiKit.NavyLight, () => SceneManager.LoadScene(menuScene), 32);
            UiKit.Place((RectTransform)menu.transform, new Vector2(1f, 1f), new Vector2(-40f, -36f), new Vector2(260f, 90f));

            _message = UiKit.Label(canvas, "", 150, Color.white);
            UiKit.Place(_message.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1600f, 220f));
            var outline = _message.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.6f);
            outline.effectDistance = new Vector2(4f, -4f);
            _message.enabled = false;

            // Calibration
            var calibration = UiKit.Panel(canvas, "Calibration", UiKit.Navy);
            _calibrationPanel = calibration.rectTransform;
            UiKit.Place(_calibrationPanel, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1240f, 700f));
            _calibrationTitle = UiKit.Label(calibration.transform, "Stani tako da te kamera vidi cijelog", 54, Color.white);
            UiKit.Place(_calibrationTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(1180f, 80f));
            var hint = UiKit.Label(calibration.transform, "2 do 3 metra od mobitela. U igri: korak lijevo-desno, skok i ruke brane gol.\nDodirni ekran za početak bez ovoga.", 30,
                new Color(1f, 1f, 1f, 0.8f), TextAnchor.UpperCenter, false);
            UiKit.Place(hint.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(1180f, 100f));

            var frame = new GameObject("Preview Frame", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            frame.SetParent(calibration.transform, false);
            UiKit.Place(frame, new Vector2(0.5f, 0.5f), new Vector2(0f, -30f), new Vector2(400f, 300f));
            _preview = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _preview.transform.SetParent(frame, false);
            _preview.raycastTarget = false;

            _calibrationText = UiKit.Label(calibration.transform, "", 44, Color.white);
            _calibrationText.supportRichText = true;
            UiKit.Place(_calibrationText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(1180f, 70f));
            var barBack = UiKit.Panel(calibration.transform, "Bar", new Color(1f, 1f, 1f, 0.15f));
            UiKit.Place(barBack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 46f), new Vector2(900f, 34f));
            _calibrationBar = UiKit.Panel(barBack.transform, "Fill", UiKit.Lime);
            UiKit.Fill(_calibrationBar.rectTransform);
            SetBar(0f);
            _skip = UiKit.Button(calibration.transform, "IGRAJ SVEJEDNO", UiKit.Lime, FinishCalibration, 40);
            UiKit.Place((RectTransform)_skip.transform, new Vector2(1f, 0.5f), new Vector2(-30f, -30f), new Vector2(330f, 130f));
            _skip.gameObject.SetActive(false);

            // Results
            var result = UiKit.Panel(canvas, "Results", UiKit.Navy);
            _resultPanel = result.rectTransform;
            UiKit.Place(_resultPanel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 640f));
            _resultTitle = UiKit.Label(result.transform, "", 84, UiKit.Lime);
            UiKit.Place(_resultTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(1040f, 110f));
            _resultText = UiKit.Label(result.transform, "", 44, Color.white, TextAnchor.UpperCenter, false);
            UiKit.Place(_resultText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -180f), new Vector2(1040f, 160f));
            var again = UiKit.Button(result.transform, "IGRAJ PONOVO", UiKit.Lime, () => Restart(false), 48);
            UiKit.Place((RectTransform)again.transform, new Vector2(0.5f, 0f), new Vector2(-250f, 60f), new Vector2(460f, 150f));
            var back = UiKit.Button(result.transform, "IZBORNIK", UiKit.NavyLight, () => SceneManager.LoadScene(menuScene), 48);
            UiKit.Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(250f, 60f), new Vector2(460f, 150f));
            _resultPanel.gameObject.SetActive(false);
        }

        void UpdateScore()
        {
            int saves = 0;
            for (int i = 0; i < _dots.Length; i++)
            {
                bool played = i < _results.Count;
                if (played && _results[i]) saves++;
                _dots[i].color = !played ? new Color(1f, 1f, 1f, 0.25f) : _results[i] ? UiKit.Lime : UiKit.Red;
            }
            _score.text = $"OBRANE: {saves}";
        }

        void ShowMessage(string text, Color color, float seconds)
        {
            _message.text = text;
            _message.color = color;
            _message.enabled = true;
            _messageUntil = Time.time + seconds;
        }

        void ShowResults()
        {
            int saves = _results.FindAll(saved => saved).Count;
            _resultTitle.text = $"Obranio si {saves} od {ShotCount}!";
            string comment = saves >= 8 ? "Prava legenda gola!" : saves >= 5 ? "Odlično, još malo do savršenstva." : saves >= 3 ? "Dobar početak. Probaj skočiti prema lopti." : "Ne odustaj! Iskorači i ispruži ruke prema lopti.";
            _resultText.text = comment;
            _resultPanel.gameObject.SetActive(true);
            Sfx.Play(Sfx.LongWhistle, 0.6f);
            if (saves >= 5)
            {
                Sfx.Play(Sfx.Cheer, 1f);
                _crowdJump = 1.2f;
                _crowdTime = 0f;
            }
        }
    }
}
