using System.Text;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The tracking check in the settings: the camera picture with both skeletons (joints coloured by how sure the
    /// tracking is, a box around each player), the speeds and delays, the moves as they are recognised, and a guided
    /// calibration for one player after the other. Everything it finds goes to the log.
    /// </summary>
    public sealed class TrackingPage : MonoBehaviour
    {
        enum Step { Distance, Still, HandsUp, RightHand, StepLeft, StepRight, Punch, Ready }

        static readonly string[] Ask =
        {
            "Stani 2–3 m od mobitela, da te kamera vidi cijelog", "Stoj mirno, ruke malo od tijela", "Digni OBJE ruke iznad glave",
            "Digni samo DESNU ruku", "Korakni ULIJEVO", "Korakni UDESNO", "Udari šakom prema kameri", "Spremno!",
        };
        const float StepTimeout = 20f;

        PlayersView _view;
        Text _numbers, _moves, _task, _done;
        Image _bar;
        readonly string[] _lastMoves = { "", "" };
        readonly int[] _cursor = new int[2];
        readonly bool[] _skipped = new bool[8];
        bool _running;
        int _player;
        Step _step;
        float _stepAt, _held, _refreshAt;
        int _moveCursor;

        /// <summary>For the menu test: the step's text now.</summary>
        public string Task => _task != null ? _task.text : "";

        public void Build(RectTransform area)
        {
            _view = PlayersView.Create(area, new Vector2(860f, 645f));
            _view.detailed = true;
            UiKit.Place(_view.Rect, new Vector2(0f, 1f), new Vector2(34f, -34f), new Vector2(860f, 645f));

            var title = Look.Text(area, "Brzina", 30, Look.Teal, TextAnchor.MiddleLeft);
            UiKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(930f, -26f), new Vector2(660f, 40f));
            _numbers = Look.Text(area, "", 25, Look.Ink, TextAnchor.UpperLeft, false);
            _numbers.lineSpacing = 1.12f;
            UiKit.Place(_numbers.rectTransform, new Vector2(0f, 1f), new Vector2(930f, -70f), new Vector2(680f, 200f));
            var movesTitle = Look.Text(area, "Prepoznati pokreti", 30, Look.Teal, TextAnchor.MiddleLeft);
            UiKit.Place(movesTitle.rectTransform, new Vector2(0f, 1f), new Vector2(930f, -272f), new Vector2(660f, 40f));
            _moves = Look.Text(area, "", 25, Look.Ink, TextAnchor.UpperLeft, false);
            UiKit.Place(_moves.rectTransform, new Vector2(0f, 1f), new Vector2(930f, -316f), new Vector2(680f, 80f));

            _task = Look.Text(area, "", 34, Look.Orange, TextAnchor.UpperLeft);
            UiKit.Place(_task.rectTransform, new Vector2(0f, 1f), new Vector2(930f, -408f), new Vector2(680f, 90f));
            var track = Look.Image(area, "Track", Look.Round, new Color(0f, 0f, 0f, 0.12f), true);
            Look.Radius(track, 8f);
            UiKit.Place(track.rectTransform, new Vector2(0f, 1f), new Vector2(930f, -500f), new Vector2(660f, 16f));
            _bar = Look.Image(track.transform, "Fill", Look.Round, Look.Green, true);
            Look.Radius(_bar, 8f);
            UiKit.Fill(_bar.rectTransform);
            _bar.rectTransform.pivot = new Vector2(0f, 0.5f);
            _done = Look.Text(area, "", 24, new Color(0.25f, 0.42f, 0.38f), TextAnchor.UpperLeft, false);
            UiKit.Place(_done.rectTransform, new Vector2(0f, 1f), new Vector2(930f, -526f), new Vector2(680f, 60f));

            var start = Look.Pill(area, "KALIBRIRAJ IGRAČE", Look.Green, Begin, 32, Look.Icon("check"));
            Look.PlacePill(start, new Vector2(0f, 0f), new Vector2(930f, 34f), new Vector2(420f, 92f));
            var info = Look.Pill(area, "INFO", Color.white, () => DebugOverlay.Enabled = !DebugOverlay.Enabled, 26, Look.Icon("info"));
            Look.PlacePill(info, new Vector2(0f, 0f), new Vector2(1370f, 34f), new Vector2(220f, 92f));
        }

        void OnEnable()
        {
            BodySpace.Ensure();
            BodySpace.EnsureSecond();
            _running = false;
        }

        BodySpace BodyOf(int p) => p == 0 ? BodySpace.Instance : BodySpace.Second;

        public void Begin()
        {
            _running = true;
            _player = 0;
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.RecalibrateBones();
            FileLog.Write("[Calibration] Started");
            GoTo(Step.Distance);
        }

        void GoTo(Step step)
        {
            if (step == Step.Distance) System.Array.Clear(_skipped, 0, _skipped.Length);
            _step = step;
            _stepAt = Time.unscaledTime;
            _held = 0f;
            var body = BodyOf(_player);
            if (body != null) _moveCursor = body.Motion.Now;
            if (step != Step.Distance) ArcadeSfx.Play(ArcadeSfx.Tick, 0.7f);
        }

        void Update()
        {
            var tracker = PoseTracker.Instance;
            if (tracker == null || _view == null) return;
            for (int p = 0; p < 2; p++) Watch(p, tracker);
            if (Time.unscaledTime > _refreshAt)
            {
                _refreshAt = Time.unscaledTime + 0.25f;
                Numbers(tracker);
            }
            if (_running) Guide(tracker);
            else
            {
                _task.text = tracker.HasPose ? "Mrdaj se i gledaj prepoznaje li te dobro." : "Stani ispred mobitela, 2–3 m daleko.";
                _bar.rectTransform.localScale = new Vector3(0f, 1f, 1f);
                _done.text = "Zeleno = siguran, žuto = nesiguran, crveno = pogađa.";
            }
        }

        void Watch(int p, PoseTracker tracker)
        {
            var body = BodyOf(p);
            if (body == null) return;
            foreach (var move in body.Motion.Recent)
                if (move.id >= _cursor[p]) { _cursor[p] = move.id + 1; _lastMoves[p] = Describe(move); }
            bool seen = p == 0 ? tracker.HasPose : tracker.HasSecond;
            bool doubt = tracker.People.Ambiguous;
            _view.SetState(p, doubt ? "?" : _running && p == _player ? "ti si na redu" : tracker.People.People[p].Calibrated ? "izmjeren ✓" : "stoj ravno…", doubt ? Look.Yellow : Color.white);
            if (!seen) _lastMoves[p] = "nije u slici";
            else if (_lastMoves[p] == "nije u slici") _lastMoves[p] = "–";
            _moves.text = $"Igrač 1: {_lastMoves[0]}\nIgrač 2: {_lastMoves[1]}";
        }

        static string Describe(Move m)
        {
            string hand = m.side == 0 ? "lijeva" : "desna";
            return m.kind switch
            {
                MoveKind.Punch => $"udarac, {hand} ({(m.punch == PunchKind.Straight ? "direkt" : m.punch == PunchKind.Hook ? "kroše" : m.punch == PunchKind.Uppercut ? "aperkat" : "u tijelo")}) {m.speed:0.0} m/s",
                MoveKind.Swing => $"zamah, {hand} {m.speed:0.0} m/s",
                MoveKind.Throw => $"bacanje, {hand} {m.speed:0.0} m/s",
                MoveKind.Jump => "skok",
                MoveKind.Squat => "čučanj",
                MoveKind.StepLeft => "korak ulijevo",
                MoveKind.StepRight => "korak udesno",
                _ => $"ispružena {hand} ruka",
            };
        }

        void Numbers(PoseTracker t)
        {
            float screen = 1f / Mathf.Max(Time.smoothDeltaTime, 0.001f), total = t.EstimatedLatencyMs;
            string colour = total < 100f ? "#1F8A4C" : total < 150f ? "#B7791F" : "#C53030";
            _numbers.supportRichText = true;
            _numbers.text = new StringBuilder()
                .AppendLine($"Kamera {t.CameraFps:0} slika/s   ·   Praćenje {t.TrackingFps:0}/s   ·   Ekran {screen:0}/s")
                .AppendLine($"Obrada slike {t.InferenceMs:0} ms ({(t.Simulated ? "simulacija" : t.UsesGpu ? "GPU" : "CPU")}, {t.Model})")
                .AppendLine($"Starost slike {t.LatencyMs:0} ms   ·   <color={colour}>Ukupno kašnjenje ~{total:0} ms</color>")
                .AppendLine($"Ponovna pokretanja: kamera {t.CameraRestarts}, praćenje {t.TrackingRestarts}")
                .Append($"Lijevo i desno: {(t.Simulated || !t.SidesUnchecked ? "provjereno ✓" : "nije provjereno")}").ToString();
        }

        void Guide(PoseTracker tracker)
        {
            var body = BodyOf(_player);
            var person = tracker.People.People[_player];
            var seen = _player == 0 ? tracker.Visibility : tracker.Visibility2;
            bool here = body != null && body.Visible;
            string more = "";
            bool now = false;
            float need = 0.6f;
            switch (_step)
            {
                case Step.Distance:
                    need = 1f;
                    bool whole = here && seen[0] > 0.5f && seen[27] > 0.5f && seen[28] > 0.5f;
                    float torso = person.Present ? Torso(person) : 0f;
                    now = whole && torso > 0.1f && torso < 0.32f;
                    more = !here ? "" : torso >= 0.32f || !whole ? "Odmakni se malo." : torso <= 0.1f ? "Priđi malo." : "Dobro, ostani tu.";
                    break;
                case Step.Still:
                    need = 1.5f;
                    now = here && body.Motion.Velocity.magnitude < 0.25f && person.Calibrated;
                    more = person.Calibrated ? "Izmjereno." : "Mjerim ruke i noge…";
                    break;
                case Step.HandsUp: now = here && body.BothHandsUp; break;
                case Step.RightHand:
                    // Only player 1 and only when it is not known yet.
                    need = 0f;
                    now = _player > 0 || tracker.Simulated || !tracker.SidesUnchecked || tracker.FixSidesFromRaisedRightHand();
                    break;
                case Step.StepLeft: need = 0f; now = here && body.Motion.Next(MoveKind.StepLeft, ref _moveCursor, out _); break;
                case Step.StepRight: need = 0f; now = here && body.Motion.Next(MoveKind.StepRight, ref _moveCursor, out _); break;
                case Step.Punch: need = 0f; now = here && body.Motion.Next(MoveKind.Punch, ref _moveCursor, out _); break;
            }
            _held = now ? _held + Time.unscaledDeltaTime : 0f;
            float waited = Time.unscaledTime - _stepAt;
            if (_step != Step.Ready)
            {
                if (now && _held >= need) { FileLog.Write($"[Calibration] P{_player + 1} {_step}: ok after {waited:0.0} s"); GoTo(_step + 1); }
                else if (here && waited > StepTimeout && _step != Step.Distance)
                {
                    _skipped[(int)_step] = true;
                    FileLog.Write($"[Calibration] P{_player + 1} {_step}: not recognised in {StepTimeout:0} s, skipped");
                    GoTo(_step + 1);
                }
            }
            else if (waited > 2.5f)
            {
                // The other player, when there is one.
                if (_player == 0 && tracker.HasSecond) { _player = 1; GoTo(Step.Distance); return; }
                _running = false;
                FileLog.Write("[Calibration] Finished");
                ArcadeSfx.Play(ArcadeSfx.Fanfare, 0.5f);
                return;
            }
            int failed = 0;
            foreach (bool s in _skipped) if (s) failed++;
            string result = failed == 0 ? "Spremno! Sve prepoznajem." : $"Spremno, ali {failed} {(failed == 1 ? "pokret nisam prepoznao" : "pokreta nisam prepoznao")}.";
            _task.text = $"Igrač {_player + 1}: {(_step == Step.Ready ? result : Ask[(int)_step])}";
            _done.text = more;
            _bar.rectTransform.localScale = new Vector3((int)_step / (float)Step.Ready, 1f, 1f);
        }

        static float Torso(PeopleTracker.Person p) => Mathf.Abs((p.Picture[11].y + p.Picture[12].y) * 0.5f - (p.Picture[23].y + p.Picture[24].y) * 0.5f);
    }
}
