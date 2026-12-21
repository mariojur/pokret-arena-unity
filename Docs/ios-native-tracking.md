# Native iPhone camera and Apple Vision tracking: design

Status: design and first code; not run on an iPhone yet. MediaPipe with WebCamTexture stays the default until the
numbers from the phone's log show that this is better.

## Why
- WebCamTexture stopped giving pictures at every scene change (28 restarts in one log from the phone). The app cannot
  see why: Unity hides the capture session's interruptions and errors.
- WebCamTexture copies each picture to the processor's memory as RGBA, and we turn and copy it again before tracking.

## Parts

| File | What it does |
|---|---|
| `Assets/Plugins/iOS/PokretCamera.mm` | Objective-C++: `AVCaptureSession`, the Vision request, the newest result. |
| `Assets/Scripts/Pose/VisionBodySource.cs` | C#, `#if UNITY_IOS && !UNITY_EDITOR`: starts and stops it, reads the newest result every frame, gives it to `PoseTracker`. |
| `Assets/Scripts/Pose/PoseTracker.cs` | A third `Engine.Vision`; `FeedPeople` takes 0, 1 or 2 people and sends them through the same `PeopleTracker` (identity, filter, bone check) as MediaPipe's. |
| Settings, `PRAĆENJE` button | MEDIAPIPE → APPLE → VISION. |

Frameworks AVFoundation, Vision, CoreMedia and CoreVideo are listed in the plugin's import settings, so Unity adds
them to the Xcode project. The code is plain Objective-C++ (no Swift), which Unity 6 compiles inside UnityFramework;
CI has no Mac to try it on first, so every compile error shows only in the `package` job.

## Capture
- Camera: rear ultra-wide, rear wide or front, as chosen in the settings; 1280x720, 30 pictures a second, 420f pixels
  (no colour conversion).
- `alwaysDiscardsLateVideoFrames = YES` and one serial queue: when tracking is slower than the camera, old pictures are
  dropped, never queued.
- The session belongs to the app and not to a scene, so a scene change does not touch it.
- Interruptions (call, another app, too hot) and runtime errors are observed and counted. After an interruption ends
  the system resumes the session itself; after a media services reset the plugin starts it again. In the background it
  stops, in the foreground it starts.

## Tracking
- `VNDetectHumanBodyPoseRequest`, on the device, several people, 19 points in the picture with a confidence each.
- Vision has no fingers, heels, toes or depth. The 33 landmarks the games use are filled like this: index finger and
  thumb a little beyond the wrist along the forearm, heels and toes under the ankle, all with the confidence of the
  joint they come from. Depth of the hands comes from how short the arm looks compared with its measured length
  (towards the camera). **This is the weak point:** a straight punch is seen only as a shortening arm. MediaPipe
  gives a real depth guess, so punches must be compared before switching.
- The hand model (open hand / fist) needs the picture itself: the plugin gives a small RGBA picture (at most 640 wide)
  only when asked (menu, calibration), so the games pay nothing for it.

## Handing over
- A slot with a sequence lock: the camera queue writes the result (picture number, capture time, result time, people,
  57 numbers each) and Unity's main thread copies it without waiting. If a write happens at that moment, it tries again.
- C# calls (all `DllImport("__Internal")`):
  - `int pokret_start(int camera)`, `void pokret_stop()`
  - `int pokret_latest(float* data, int capacity, double* times)` → people found, or -1 when there is nothing new
  - `int pokret_preview(byte* rgba, int capacity, int* width, int* height)`
  - `void pokret_stats(int* values)` → pictures, dropped, interruptions, errors, running

## Measuring against MediaPipe on the phone
The log's `moves` line and the tracking check page show the same numbers for every engine. For each engine play the
same two rounds (Boks and Tenis, two minutes each, first one player, then two) and compare:
1. tracking results a second, processing time, age of the picture, estimated total delay (from the capture time stamp);
2. camera restarts and interruptions; pictures dropped;
3. how sure wrists, knees and ankles are (`moves` line);
4. punches and swings the player made against those recognised;
5. how long two players stay "not sure", and exchanges of identity;
6. phone heat and screen pictures a second after five minutes.

Vision becomes the default only if it is not worse in 4 and 5 and better in 1 or 2. If only the capture is better, the
second step is to give the plugin's pictures to MediaPipe instead of WebCamTexture's.

## Risks
- Compile errors can be seen only in CI; a crash while starting would lock the player out. As with ARKit and the GPU,
  a "trying" mark is saved before the start and removed when the first result comes; a start that died goes back to MediaPipe.
- WebCamTexture and the plugin cannot use the camera together: `PoseTracker` stops one before it starts the other.
