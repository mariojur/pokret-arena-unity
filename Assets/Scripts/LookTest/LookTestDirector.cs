using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace PokretArena.LookTest
{
    /// <summary>
    /// Plays one penalty over and over: idle, run-up, shot, dive. It exists to judge the look of the game,
    /// so nothing here reacts to the player.
    /// </summary>
    public sealed class LookTestDirector : MonoBehaviour
    {
        [Serializable]
        public struct Shot
        {
            public string name;
            /// <summary>Seconds into the penalty.</summary>
            public float time;
            public Vector3 position, lookAt;
            public float fieldOfView;
        }

        const float IdleTime = 2f, RunSpeed = 3.4f, FlightTime = 0.62f, CycleTime = 7f, BallRadius = 0.11f;

        [SerializeField] Animator shooter, keeper;
        [SerializeField] Transform ball;
        [SerializeField] Vector3 runStart, kickSpot, ballSpot, target;
        [SerializeField] float kickContact;
        [SerializeField] Shot[] shots;

        float _time;
        string _shooterState, _keeperState;

        public void Assign(Animator shooterAnimator, Animator keeperAnimator, Transform ballTransform, Vector3 start, Vector3 kick, Vector3 ballAt, Vector3 goalTarget, float contact, Shot[] cameraShots)
        {
            shooter = shooterAnimator;
            keeper = keeperAnimator;
            ball = ballTransform;
            runStart = start;
            kickSpot = kick;
            ballSpot = ballAt;
            target = goalTarget;
            kickContact = contact;
            shots = cameraShots;
        }

        float KickStart => IdleTime + Vector3.Distance(runStart, kickSpot) / RunSpeed;
        float Contact => KickStart + kickContact;

        void Start() => Application.targetFrameRate = 60;

        void Update()
        {
            _time += Time.deltaTime;
            if (_time >= CycleTime)
            {
                _time = 0f;
                _shooterState = _keeperState = null;
            }

            MoveShooter();
            MoveKeeper();
            MoveBall();
        }

        void MoveShooter()
        {
            float run = Mathf.InverseLerp(IdleTime, KickStart, _time);
            shooter.transform.position = Vector3.Lerp(runStart, kickSpot, run);
            if (_time < IdleTime) Play(shooter, ref _shooterState, "Idle", 0f);
            else if (_time < KickStart) Play(shooter, ref _shooterState, "Jog", 0.15f);
            else if (_time < KickStart + 1.3f) Play(shooter, ref _shooterState, "Kick", 0.12f);
            else Play(shooter, ref _shooterState, "Idle", 0.25f);
        }

        void MoveKeeper()
        {
            if (_time < Contact - 0.05f) Play(keeper, ref _keeperState, "Ready", 0f);
            else Play(keeper, ref _keeperState, "Dive", 0.08f);
        }

        void MoveBall()
        {
            float flight = (_time - Contact) / FlightTime;
            if (flight <= 0f)
            {
                ball.SetPositionAndRotation(ballSpot, Quaternion.identity);
                return;
            }

            Vector3 position = Vector3.Lerp(ballSpot, target, flight);
            position.y += 4f * 0.45f * Mathf.Clamp01(flight) * (1f - Mathf.Clamp01(flight));
            if (flight > 1f)
            {
                // Caught by the net: the ball drops and bounces out.
                float after = (_time - Contact) - FlightTime;
                float fall = target.y - BallRadius, drop = Mathf.Sqrt(2f * fall / 9.81f);
                position = target;
                position.z -= 0.35f * (1f - Mathf.Exp(-3f * after));
                position.y = after < drop
                    ? target.y - 4.905f * after * after
                    : BallRadius + 0.3f * fall * Mathf.Exp(-2.2f * (after - drop)) * Mathf.Abs(Mathf.Sin(5f * (after - drop)));
            }
            ball.SetPositionAndRotation(position, Quaternion.Euler(_time * 900f, 0f, _time * 260f));
        }

        static void Play(Animator animator, ref string current, string state, float blend)
        {
            if (current == state) return;
            current = state;
            if (blend <= 0f) animator.Play(state, 0, 0f);
            else animator.CrossFadeInFixedTime(state, blend, 0, 0f);
        }

        /// <summary>Saves one picture per camera shot, each at its own moment of the penalty.</summary>
        public void CaptureShots() => StartCoroutine(Capture());

        IEnumerator Capture()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
            Directory.CreateDirectory(folder);
            var view = Camera.main;
            Vector3 position = view.transform.position;
            Quaternion rotation = view.transform.rotation;
            float fieldOfView = view.fieldOfView;

            foreach (var shot in shots)
            {
                _time = CycleTime;
                yield return null;
                while (_time < shot.time) yield return null;
                Time.timeScale = 0f;
                yield return new WaitForEndOfFrame();

                view.transform.position = shot.position;
                view.transform.LookAt(shot.lookAt);
                view.fieldOfView = shot.fieldOfView;
                string file = Path.Combine(folder, $"LookTest_{shot.name}.png");
                File.WriteAllBytes(file, Render(view));
                Debug.Log($"[LookTest] {file} at {_time:0.00} s, {1f / Time.smoothDeltaTime:0} FPS");

                view.transform.SetPositionAndRotation(position, rotation);
                view.fieldOfView = fieldOfView;
                Time.timeScale = 1f;
                yield return null;
            }
            Debug.Log("[LookTest] Capture finished");
        }

        static byte[] Render(Camera view)
        {
            const int width = 1920, height = 1080;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            view.targetTexture = target;
            view.Render();
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            view.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            byte[] png = picture.EncodeToPNG();
            Destroy(picture);
            return png;
        }
    }
}
