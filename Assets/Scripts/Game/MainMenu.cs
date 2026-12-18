using PokretArena.Pose;
using PokretArena.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PokretArena.Game
{
    /// <summary>The first screen: the stadium turning slowly behind big buttons that work with a raised hand.</summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] string gameScene = "Penali";
        [SerializeField] Camera view;
        [SerializeField] Vector3 orbitCentre = new Vector3(0f, 2f, -40f);
        [SerializeField] float orbitRadius = 46f, orbitHeight = 17f, orbitSpeed = 3f;

        Button _camera, _sides, _info;
        RawImage _preview;
        Text _status;
        float _angle = 200f;

        public void Assign(Camera camera) => view = camera;

        void Start()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            DebugOverlay.Ensure();
            Sfx.StartAmbience(0.25f);
            BuildScreen();
            Refresh();
        }

        void BuildScreen()
        {
            var canvas = UiKit.Canvas("Menu", 10, transform).transform;

            // A dark band on the left keeps the text readable over the bright stadium.
            var band = UiKit.Panel(canvas, "Band", new Color(0.02f, 0.04f, 0.11f, 0.78f), false);
            band.rectTransform.anchorMin = Vector2.zero;
            band.rectTransform.anchorMax = new Vector2(0f, 1f);
            band.rectTransform.pivot = new Vector2(0f, 0.5f);
            band.rectTransform.sizeDelta = new Vector2(820f, 0f);

            var title = UiKit.Label(canvas, "POKRET ARENA", 112, Color.white, TextAnchor.UpperLeft);
            UiKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(80f, -60f), new Vector2(1100f, 140f));
            var subtitle = UiKit.Label(canvas, "Igraj cijelim tijelom", 44, UiKit.Lime, TextAnchor.UpperLeft, false);
            UiKit.Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(86f, -190f), new Vector2(900f, 60f));

            var play = UiKit.Button(canvas, "PENALI", UiKit.Lime, () => SceneManager.LoadScene(gameScene), 76, "Ti si golman  ·  obrani 10 udaraca");
            UiKit.Place((RectTransform)play.transform, new Vector2(0f, 1f), new Vector2(80f, -300f), new Vector2(660f, 230f));

            _camera = UiKit.Button(canvas, "", UiKit.NavyLight, ToggleCamera, 40);
            _camera.gameObject.AddComponent<SlowPress>();
            UiKit.Place((RectTransform)_camera.transform, new Vector2(0f, 1f), new Vector2(80f, -570f), new Vector2(660f, 110f));
            _sides = UiKit.Button(canvas, "", UiKit.NavyLight, ToggleSides, 34);
            _sides.gameObject.AddComponent<SlowPress>();
            UiKit.Place((RectTransform)_sides.transform, new Vector2(0f, 1f), new Vector2(80f, -700f), new Vector2(660f, 110f));
            _info = UiKit.Button(canvas, "", UiKit.NavyLight, ToggleInfo, 34);
            UiKit.Place((RectTransform)_info.transform, new Vector2(0f, 1f), new Vector2(80f, -830f), new Vector2(320f, 100f));
            var search = UiKit.Button(canvas, "OKRENI SLIKU", UiKit.NavyLight, SearchAgain, 34);
            search.gameObject.AddComponent<SlowPress>();
            UiKit.Place((RectTransform)search.transform, new Vector2(0f, 1f), new Vector2(420f, -830f), new Vector2(320f, 100f));

            var frame = UiKit.Panel(canvas, "Camera", UiKit.Navy);
            UiKit.Place(frame.rectTransform, new Vector2(1f, 1f), new Vector2(-70f, -70f), new Vector2(600f, 440f));
            var area = new GameObject("Area", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            area.SetParent(frame.transform, false);
            UiKit.Fill(area, 14f);
            area.offsetMin = new Vector2(14f, 74f);
            _preview = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _preview.transform.SetParent(area, false);
            _preview.raycastTarget = false;
            _status = UiKit.Label(frame.transform, "", 34, Color.white);
            UiKit.Place(_status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(570f, 56f));

            var hint = UiKit.Label(canvas, "Podigni ruku, stavi krug na gumb i drži dok se ne napuni.  Gumbi rade i na dodir.", 32,
                new Color(1f, 1f, 1f, 0.9f), TextAnchor.LowerRight, false);
            UiKit.Place(hint.rectTransform, new Vector2(1f, 0f), new Vector2(-70f, 50f), new Vector2(1000f, 90f));
        }

        void ToggleCamera()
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

        /// <summary>Forgets how the camera picture was turned, so that it is searched again.</summary>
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
            UiKit.SetText(_sides, tracker != null && tracker.SwapSides ? "LIJEVO-DESNO: ZAMIJENJENO" : "LIJEVO-DESNO: NORMALNO");
            UiKit.SetText(_info, DebugOverlay.Enabled ? "INFO: UKLJUČEN" : "INFO: ISKLJUČEN");
        }

        void Update()
        {
            if (view != null)
            {
                _angle += orbitSpeed * Time.deltaTime;
                Vector3 offset = Quaternion.Euler(0f, _angle, 0f) * new Vector3(0f, orbitHeight, -orbitRadius);
                view.transform.position = orbitCentre + offset;
                view.transform.LookAt(orbitCentre + Vector3.up * 2f);
            }

            var tracker = PoseTracker.Instance;
            // The camera may change by itself, for example when the chosen one does not start.
            if (Time.frameCount % 30 == 0) Refresh();
            CameraPreview.Show(_preview, tracker);
            if (tracker == null) _status.text = "Nema kamere";
            else if (tracker.HasPose)
            {
                _status.text = "Vidim te!";
                _status.color = UiKit.Lime;
            }
            else
            {
                _status.text = tracker.Status == "Tražim osobu…" ? "Stani ispred kamere" : tracker.Status;
                _status.color = Color.white;
            }
        }
    }
}
