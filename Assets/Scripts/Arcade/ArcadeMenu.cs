using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The first screen: the player's glowing figure on the stage, and a big tile for every game.
    /// Tiles and settings work with the raised hand (hold still) and by touch.
    /// </summary>
    public sealed class ArcadeMenu : MonoBehaviour
    {
        public struct GameInfo
        {
            public string scene, title, line;
            public Color color;
        }

        public static readonly GameInfo[] Games =
        {
            new GameInfo { scene = "Rez", title = "KRISTALNI\nREZ", line = "Sijeci kristale\nzamahom ruke", color = Neon.Cyan },
            new GameInfo { scene = "Boks", title = "NEON\nBOKS", line = "Udaraj mete,\nizmiči se tijelom", color = Neon.Magenta },
            new GameInfo { scene = "Zid", title = "ZID\nIDE", line = "Uklopi tijelo\nu otvor zida", color = Neon.Lime },
            new GameInfo { scene = "Ritam", title = "RITAM\nPOZA", line = "Pogodi pozu\nu ritmu glazbe", color = Neon.Yellow },
            new GameInfo { scene = "Tenis", title = "SVJETLOSNI\nTENIS", line = "Odbij lopticu\nzamahom ruke", color = Neon.Orange },
        };

        Button _camera, _sides, _info;
        RawImage _preview;
        Text _status;
        ArcadeStage _stage;

        void Start()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            DebugOverlay.Ensure();
            BodySpace.Ensure();
            if (PoseTracker.Instance != null) PoseTracker.Instance.MaxPeople = 1;
            _stage = ArcadeStage.Build(ArcadeStage.Theme.Default);
            _stage.Speed = 1.5f;
            new GameObject("Player").AddComponent<NeonAvatar>();
            ArcadeSfx.PlayMusic(0.35f);
            if (HandCursor.Instance != null) HandCursor.Instance.Active = true;
            BuildScreen();
            Refresh();
        }

        void BuildScreen()
        {
            var canvas = UiKit.Canvas("Menu", 10, transform).transform;

            var title = UiKit.Label(canvas, "POKRET ARENA", 92, Color.white, TextAnchor.UpperLeft);
            UiKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(70f, -40f), new Vector2(1100f, 110f));
            var glow = title.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(Neon.Magenta.r, Neon.Magenta.g, Neon.Magenta.b, 0.6f);
            glow.effectDistance = new Vector2(3f, -3f);
            var subtitle = UiKit.Label(canvas, "Igraj cijelim tijelom  ·  podigni ruku i drži krug na igri", 36, Neon.Cyan, TextAnchor.UpperLeft, false);
            UiKit.Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(76f, -150f), new Vector2(1300f, 50f));

            const float width = 336f, gap = 26f;
            float left = -(Games.Length * width + (Games.Length - 1) * gap) * 0.5f + width * 0.5f;
            for (int i = 0; i < Games.Length; i++) Tile(canvas, Games[i], new Vector2(left + i * (width + gap), 90f), new Vector2(width, 430f));

            var dark = new Color(0.06f, 0.04f, 0.16f, 0.88f);
            _camera = UiKit.Button(canvas, "", dark, NextCamera, 30);
            _camera.gameObject.AddComponent<SlowPress>();
            UiKit.Place((RectTransform)_camera.transform, Vector2.zero, new Vector2(60f, 40f), new Vector2(560f, 96f));
            _sides = UiKit.Button(canvas, "", dark, ToggleSides, 28);
            _sides.gameObject.AddComponent<SlowPress>();
            UiKit.Place((RectTransform)_sides.transform, Vector2.zero, new Vector2(640f, 40f), new Vector2(400f, 96f));
            var search = UiKit.Button(canvas, "OKRENI SLIKU", dark, SearchAgain, 28);
            search.gameObject.AddComponent<SlowPress>();
            UiKit.Place((RectTransform)search.transform, Vector2.zero, new Vector2(1060f, 40f), new Vector2(280f, 96f));
            _info = UiKit.Button(canvas, "", dark, ToggleInfo, 28);
            UiKit.Place((RectTransform)_info.transform, Vector2.zero, new Vector2(1360f, 40f), new Vector2(170f, 96f));

            var frame = UiKit.Panel(canvas, "Camera", dark);
            UiKit.Place(frame.rectTransform, new Vector2(1f, 1f), new Vector2(-50f, -40f), new Vector2(330f, 290f));
            var area = new GameObject("Area", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            area.SetParent(frame.transform, false);
            UiKit.Fill(area, 10f);
            area.offsetMin = new Vector2(10f, 56f);
            _preview = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _preview.transform.SetParent(area, false);
            _preview.raycastTarget = false;
            _status = UiKit.Label(frame.transform, "", 28, Color.white);
            UiKit.Place(_status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(320f, 44f));
        }

        static void Tile(Transform parent, GameInfo game, Vector2 position, Vector2 size)
        {
            bool ready = Application.CanStreamedLevelBeLoaded(game.scene);
            var button = UiKit.Button(parent, "", new Color(game.color.r, game.color.g, game.color.b, ready ? 0.95f : 0.35f),
                () => SceneManager.LoadScene(game.scene), 10);
            button.interactable = ready;
            var rect = UiKit.Place((RectTransform)button.transform, new Vector2(0.5f, 0.5f), position, size);
            Object.Destroy(button.GetComponentInChildren<Text>().gameObject);

            var inner = UiKit.Panel(rect, "Inner", new Color(0.03f, 0.02f, 0.09f, 0.9f));
            UiKit.Fill(inner.rectTransform, 7f);
            var stripe = UiKit.Panel(rect, "Stripe", game.color);
            UiKit.Place(stripe.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(size.x - 60f, 10f));
            var name = UiKit.Label(rect, game.title, 50, Color.white);
            UiKit.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(size.x - 30f, 140f));
            var line = UiKit.Label(rect, game.line, 30, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter, false);
            UiKit.Place(line.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(size.x - 30f, 110f));
            var action = UiKit.Panel(rect, "Play", ready ? game.color : new Color(0.3f, 0.3f, 0.35f, 0.9f));
            UiKit.Place(action.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(size.x - 70f, 84f));
            var actionText = UiKit.Label(action.transform, ready ? "IGRAJ" : "USKORO", 40, ready ? UiKit.Ink : Color.white, TextAnchor.MiddleCenter, true, false);
            UiKit.Fill(actionText.rectTransform);
        }

        void NextCamera()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.NextCamera();
            Refresh();
        }

        void ToggleSides()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.SetSwapSides(!tracker.SwapSides);
            Refresh();
        }

        void SearchAgain()
        {
            var tracker = PoseTracker.Instance;
            if (tracker != null) tracker.ForgetOrientation();
            Refresh();
        }

        void ToggleInfo()
        {
            DebugOverlay.Enabled = !DebugOverlay.Enabled;
            Refresh();
        }

        void Refresh()
        {
            var tracker = PoseTracker.Instance;
            UiKit.SetText(_camera, tracker != null ? $"KAMERA: {PoseTracker.Label(tracker.Choice)}" : "KAMERA");
            UiKit.SetText(_sides, tracker != null && tracker.SwapSides ? "LIJEVO-DESNO: OKRENUTO" : "LIJEVO-DESNO: NORMALNO");
            UiKit.SetText(_info, DebugOverlay.Enabled ? "INFO: DA" : "INFO: NE");
        }

        void Update()
        {
            var tracker = PoseTracker.Instance;
            if (Time.frameCount % 30 == 0) Refresh();
            CameraPreview.Show(_preview, tracker);
            if (tracker == null) _status.text = "Nema kamere";
            else if (tracker.HasPose)
            {
                _status.text = "Vidim te!";
                _status.color = Neon.Lime;
            }
            else
            {
                _status.text = tracker.Status == "Tražim osobu…" ? "Stani ispred kamere" : tracker.Status;
                _status.color = Color.white;
            }
        }
    }
}
