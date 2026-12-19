#if UNITY_IOS
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace PokretArena.Pose
{
    /// <summary>
    /// Apple's own body tracking (ARKit, rear camera, A12 chip or newer): a 3D skeleton that the phone fits to the
    /// person, usually steadier than MediaPipe on an iPhone. Its joints are turned into the 33 MediaPipe landmarks the
    /// games read from <see cref="PoseTracker"/>, so the games do not change. The picture positions come from projecting
    /// the 3D joints into the camera view, the same way the screen would show them.
    /// Runs only on the iPhone; the editor and the two-player wall game use MediaPipe.
    /// </summary>
    public sealed class AppleBodySource : MonoBehaviour
    {
        /// <summary>ARKit joint for each of the 33 MediaPipe landmarks (ARKit's 91-joint body skeleton).</summary>
        static readonly int[] FromArKit =
        {
            58,                 // 0 nose
            54, 54, 54,         // 1-3 left eye
            59, 59, 59,         // 4-6 right eye
            51, 51,             // 7-8 ears (head)
            53, 53,             // 9-10 mouth (chin)
            20, 64,             // 11-12 shoulders (upper arm joints)
            21, 65,             // 13-14 elbows
            22, 66,             // 15-16 wrists
            35, 79,             // 17-18 little fingers
            25, 69,             // 19-20 index fingers
            45, 89,             // 21-22 thumbs
            2, 7,               // 23-24 hips (upper legs)
            3, 8,               // 25-26 knees
            4, 9,               // 27-28 ankles (feet)
            4, 9,               // 29-30 heels
            5, 10,              // 31-32 toes
        };

        static AppleBodySource _instance;
        GameObject _root;
        ARSession _session;
        ARHumanBodyManager _bodies;
        ARCameraManager _camera;
        Matrix4x4 _projection = Matrix4x4.identity;
        bool _hasProjection;
        PoseTracker _tracker;
        Texture2D _preview;
        int _frame;
        float _frameAt;
        readonly Vector3[] _body = new Vector3[PoseTracker.LandmarkCount];
        readonly Vector2[] _picture = new Vector2[PoseTracker.LandmarkCount];
        readonly float[] _visibility = new float[PoseTracker.LandmarkCount];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            PoseTracker.AppleStart = Begin;
            PoseTracker.AppleStop = End;
        }

        /// <summary>Starts ARKit body tracking. Reports through <see cref="PoseTracker.AppleResult"/>: true when it runs.</summary>
        static IEnumerator Begin(PoseTracker tracker)
        {
            tracker.AppleResult = false;
            var general = XRGeneralSettings.Instance;
            if (general == null || general.Manager == null)
            {
                FileLog.Write("[AppleBody] No XR settings in the build");
                yield break;
            }
            if (general.Manager.activeLoader == null)
            {
                yield return general.Manager.InitializeLoader();
                if (general.Manager.activeLoader == null)
                {
                    FileLog.Write("[AppleBody] ARKit could not start");
                    yield break;
                }
            }
            yield return ARSession.CheckAvailability();
            if (ARSession.state == ARSessionState.Unsupported)
            {
                FileLog.Write("[AppleBody] ARKit is not supported on this phone");
                StopLoader();
                yield break;
            }
            general.Manager.StartSubsystems();

            if (_instance == null)
            {
                var go = new GameObject("Apple Body Tracking");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<AppleBodySource>();
            }
            _instance._tracker = tracker;
            _instance.Build();
            // Body tracking needs a few frames before it says whether it is supported.
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until && (_instance._bodies.descriptor == null)) yield return null;
            var descriptor = _instance._bodies.descriptor;
            if (descriptor == null || !descriptor.supportsHumanBody3D)
            {
                FileLog.Write($"[AppleBody] 3D body tracking not supported (descriptor {(descriptor == null ? "missing" : "without 3D bodies")})");
                End();
                yield break;
            }
            FileLog.Write("[AppleBody] ARKit body tracking runs");
            tracker.AppleResult = true;
        }

        static void End()
        {
            if (_instance != null && _instance._root != null)
            {
                Destroy(_instance._root);
                _instance._root = null;
            }
            StopLoader();
            FileLog.Write("[AppleBody] ARKit body tracking stopped");
        }

        static void StopLoader()
        {
            var general = XRGeneralSettings.Instance;
            if (general == null || general.Manager == null || general.Manager.activeLoader == null) return;
            general.Manager.StopSubsystems();
            general.Manager.DeinitializeLoader();
        }

        void Build()
        {
            if (_root != null) return;
            _root = new GameObject("AR");
            _root.SetActive(false);
            _root.transform.SetParent(transform, false);
            _session = _root.AddComponent<ARSession>();
            _session.matchFrameRateRequested = false;

            var origin = new GameObject("XR Origin");
            origin.transform.SetParent(_root.transform, false);
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(origin.transform, false);
            var view = new GameObject("AR Camera");
            view.transform.SetParent(offset.transform, false);
            // The game draws its own scene; this camera only gives ARKit's camera feed and the projection.
            var camera = view.AddComponent<Camera>();
            camera.enabled = false;
            _camera = view.AddComponent<ARCameraManager>();
            _camera.requestedFacingDirection = CameraFacingDirection.World;
            _camera.autoFocusRequested = true;
            _camera.frameReceived += OnFrame;
            var xrOrigin = origin.AddComponent<XROrigin>();
            xrOrigin.Camera = camera;
            xrOrigin.CameraFloorOffsetObject = offset;
            _bodies = origin.AddComponent<ARHumanBodyManager>();
            _bodies.pose3DRequested = true;
            _bodies.pose2DRequested = false;
            _bodies.pose3DScaleEstimationRequested = false;
            _root.SetActive(true);
        }

        void OnFrame(ARCameraFrameEventArgs args)
        {
            if (args.projectionMatrix.HasValue)
            {
                _projection = args.projectionMatrix.Value;
                _hasProjection = true;
            }
            _frameAt = Time.realtimeSinceStartup;
            var hand = HandPose.Instance;
            bool wantHand = hand != null && hand.Ready && _tracker != null && _tracker.HasPose;
            if (++_frame % 3 == 0 || wantHand) UsePicture(_frame % 3 == 0, wantHand ? hand : null);
        }

        void Update()
        {
            if (_root == null || _tracker == null || _bodies == null) return;
            ARHumanBody body = null;
            foreach (var candidate in _bodies.trackables)
                if (candidate.trackingState == TrackingState.Tracking) { body = candidate; break; }

            if (body == null || !_hasProjection || !CameraPose(out var cameraPosition, out var cameraRotation))
            {
                _tracker.Feed(false, null, null, null, 0f, Screen.width / (float)Screen.height);
                return;
            }
            var joints = body.joints;
            if (!joints.IsCreated || joints.Length < 91) return;

            // The world into the camera's view, as Unity's cameras do it (looking along -z in view space).
            var view = Matrix4x4.TRS(cameraPosition, cameraRotation, new Vector3(1f, 1f, -1f)).inverse;
            var toClip = _projection * view;
            Vector3 hips = body.transform.TransformPoint(joints[1].anchorPose.position);
            var inverse = Quaternion.Inverse(cameraRotation);
            for (int i = 0; i < PoseTracker.LandmarkCount; i++)
            {
                var joint = joints[FromArKit[i]];
                Vector3 world = body.transform.TransformPoint(joint.anchorPose.position);
                // Picture: 0..1, x to the right and y down, as the camera sees it.
                Vector4 clip = toClip * new Vector4(world.x, world.y, world.z, 1f);
                float w = Mathf.Abs(clip.w) > 1e-5f ? clip.w : 1e-5f;
                _picture[i] = new Vector2(clip.x / w * 0.5f + 0.5f, 0.5f - clip.y / w * 0.5f);
                // Body: metres around the hips in the camera's axes, as MediaPipe gives them (x right in the picture, y up, z away).
                Vector3 local = inverse * (world - hips);
                _body[i] = new Vector3(local.x, local.y, local.z);
                _visibility[i] = joint.tracked ? 0.95f : 0.3f;
            }
            float latency = (Time.realtimeSinceStartup - _frameAt) * 1000f;
            _tracker.Feed(true, _body, _picture, _visibility, latency, Screen.width / (float)Screen.height);
        }

        static readonly List<InputDevice> Devices = new List<InputDevice>();

        /// <summary>The phone's camera pose, from the XR input device that ARKit drives.</summary>
        static bool CameraPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.TrackedDevice, Devices);
            foreach (var device in Devices)
                if (device.TryGetFeatureValue(CommonUsages.centerEyePosition, out position) && device.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rotation))
                    return true;
            return false;
        }

        /// <summary>
        /// The camera picture for the calibration screen, small and cut to the screen's shape, because the joints are
        /// placed as on the screen. Rows top first, as the tracker's own picture.
        /// </summary>
        void UsePicture(bool preview, HandPose hand)
        {
            if (!_camera.TryAcquireLatestCpuImage(out var image)) return;
            using (image)
            {
                float screen = Screen.width / (float)Mathf.Max(Screen.height, 1);
                int cropHeight = Mathf.Min(image.height, Mathf.RoundToInt(image.width / screen));
                var input = new RectInt(0, (image.height - cropHeight) / 2, image.width, cropHeight);
                // The sensor is landscape one way round; with the phone the other way round the picture turns half a turn.
                bool turned = Screen.orientation == ScreenOrientation.LandscapeRight;
                var turn = turned ? XRCpuImage.Transformation.MirrorX | XRCpuImage.Transformation.MirrorY : XRCpuImage.Transformation.None;

                // The hand, cut out at full size for the fist reader: the small preview is too coarse for fingers.
                if (hand != null)
                {
                    hand.HandSquare(_tracker, screen, out var centre, out float side);
                    if (turned) centre = Vector2.one - centre;
                    int pixels = Mathf.Clamp(Mathf.RoundToInt(side * cropHeight), 32, cropHeight);
                    int x = Mathf.Clamp(Mathf.RoundToInt(centre.x * image.width) - pixels / 2, 0, image.width - pixels);
                    int y = Mathf.Clamp(input.y + Mathf.RoundToInt(centre.y * cropHeight) - pixels / 2, 0, image.height - pixels);
                    var buffer = hand.BeginCrop();
                    if (buffer.IsCreated)
                    {
                        var cut = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, turn)
                            { inputRect = new RectInt(x, y, pixels, pixels), outputDimensions = new Vector2Int(HandPose.CropSize, HandPose.CropSize) };
                        image.Convert(cut, buffer.Reinterpret<byte>(4));
                        hand.SendCrop();
                    }
                }
                if (!preview) return;

                var size = new Vector2Int(input.width / 4, input.height / 4);
                var conversion = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, turn) { inputRect = input, outputDimensions = size };
                if (_preview == null || _preview.width != size.x || _preview.height != size.y)
                {
                    if (_preview != null) Destroy(_preview);
                    _preview = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false) { name = "Apple Camera Picture", wrapMode = TextureWrapMode.Clamp };
                }
                var data = _preview.GetRawTextureData<byte>();
                image.Convert(conversion, data);
                _preview.Apply(false);
                _tracker.SetPreview(_preview);
            }
        }
    }
}
#endif
