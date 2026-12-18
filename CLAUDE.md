# Pokret Arena

Motion-controlled 3D sports games: the phone camera tracks the whole body and the picture goes to the TV.
Talk to Mario in simple Croatian, step by step. Code and comments are in English.

## Goal and rules
- Football penalties first, then volleyball and athletics. It must look professional.
- The genre is family games with body tracking, but everything must be original: no names, characters or looks copied from Kinect Sports, Nex Playground or KINHANK.
- Target: iPhone 14 Pro Max under the TV, landscape, rear camera, AirPlay mirroring. Not yet known whether Mario's Toshiba TV supports AirPlay.
- The player never touches the phone: menus will use a hand cursor (hover to select).
- Everything must be free. The repository is public, so commit only assets that may be redistributed (CC0). Do not commit Mixamo or Asset Store files.
- Never commit credentials, Unity licence files or `Screenshots/` (may contain the camera image).

## Running it
1. Fresh clone only: `bash Tools/fetch-mediapipe.sh` (Git Bash). The MediaPipe package (290 MB) is not in git.
2. Open the folder in Unity Hub with Unity 6000.7.0f1.
3. Open `Assets/Scenes/MainMenu` (the game: menu, then Penali) and press Play. `PoseTest` (avatar mirrors the player) and `LookTest` (stadium preview) are older tools.
4. Without a webcam: menu `Pokret Arena/Test: simulirani igrač (bez kamere)` adds a fake player; `Snimi sliku igre` saves a screenshot (only with the fake player or the test picture).
5. Tracking tests (Play with the test picture, then run the menu item; results in `Temp/*.txt`): `Test: otpornost praćenja (slika)` (glitches, stops, scene loads, absence, button), `Test: kamere (prava kamera)` (needs no test picture: camera switch and restart), `Test: napravi video osobe` + `Test: golman prati video osobe` (a rendered person steps, jumps and raises the right hand through the real tracker; the keeper must follow).
6. Orientation test: `Test: napravi sliku osobe` renders a person into `Temp/pose-test.png` (Play then uses it instead of the camera), press Play, run `Test: orijentacija (8 slučajeva)`; the result is in `Temp/orientation-test.txt`. `Test: makni sliku osobe` goes back to the camera.

## Technology and code
Unity 6 with URP and the Input System, MediaPipe Pose (MediaPipeUnityPlugin 0.16.3), MCP Unity for driving the editor.
- `Assets/Scripts/Pose`: camera, pose tracking, smoothing, mirrored avatar.
- `Assets/Scripts/Game`: main menu, the penalty game, the keeper driven by the body (`KeeperRig`), sounds made in code.
- `Assets/Scripts/UI`: hand cursor (hold the hand on a button about 1 s), screen building, info overlay.
- `Assets/Scripts/LookTest`: plays the penalty and takes the screenshots.
- `Assets/Editor`: generates both scenes. Change the code there and rerun the menu `Pokret Arena`; manual scene edits are lost.
  - `GameSetup`: menu `Pokret Arena/Složi igru`, builds MainMenu and Penali and sets the build to these two scenes.
  - `PoseTestSetup`: project and iOS settings, PoseTest scene.
  - `LookTest/`: stadium, football kits, kick and goalkeeper animations, lighting.
- `Assets/ThirdParty`: Quaternius characters and animations, Poly Haven sky, all CC0.
- `Tools/make-text-textures.ps1` draws the shirts and ad boards.

## Driving the open editor
`node Tools/mcp-call.cjs '[["execute_menu_item",{"menuPath":"Assets/Refresh"}],["wait",20]]'`
- Refresh after changing files; the editor does not notice them in the background.
- After a recompile or entering Play mode, use a new call: the connection drops, and "Play" may report a timeout although it worked.

## iPhone build (no Mac)
`.github/workflows/ios.yml`, started by hand: GameCI exports the Xcode project, a macOS runner builds an unsigned `.ipa`.
Mario installs it with Sideloadly and a free Apple ID; it expires after 7 days.
Mario adds the secrets `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD` on GitHub himself.

## Done
- Body tracking. `PoseTracker` is one object for the whole app. Camera choice (menu, saved): rear ultra-wide (default), rear wide, front. Camera start tries each camera at 640x480 and 1280x720. Watchdogs restart the camera (no picture 2.5 s) and the tracking (no answer 2 s).
- Picture orientation: phones report rotation and flipping unreliably, so the tracker tries all 8 ways (4 turns x flip) until a person is found upright, and remembers it per camera (menu button "OKRENI SLIKU" forgets it). A remembered way is never changed by glitches; only 5 s without anybody (while pictures arrive) or the button searches again. Calibration asks for the right hand to detect a mirror image. The game uses positions, not MediaPipe's left/right names, for the keeper's arms. Editor test: 8 of 8 orientations OK.
- The preview shows exactly the picture that goes to MediaPipe.
- Log file `pokret-log.txt` (status every 2 s, errors, camera values) in the app's documents; on the iPhone: Files > Na mom iPhoneu > Pokret Arena.
- Main menu with the hand cursor: Penali, camera, left-right, info overlay. Settings buttons need a longer hold (2.2 s) so they do not change by accident.
- Penali: player is the keeper (arms by IK, step sideways, jump, squat), 10 shots getting faster and more curved, saves by hand and body, crowd and sounds, score, results with "Igraj ponovo" / "Izbornik". Keeper steps are scaled by the player's torso (about 3 m per metre stepped); it calibrates itself from the first good pose. Calibration never blocks: "IGRAJ SVEJEDNO" after 8 s, or tap anywhere.
- iOS build works (GitHub Actions, "iPhone app"); Mario installs with Sideloadly. The iPhone needs Developer Mode.

## Last worked on
19.12. night: Mario's log of 02d10b0 showed tracking stuck after a scene load (picture turned again, then no new frames) and the front camera never starting. Fixed in a5f4686 (watchdogs, kept orientation, camera retries, camera choice) and 51d9b73 (keeper follows a real player, tested with a rendered moving person). Mario dislikes the graphics; that comes after the movement works.

## Known problems and unknowns
- The cause of the iPhone freeze after a scene load is unknown (no frames or no answers); the watchdogs restart whatever stopped. Check `restarts=` in pokret-log.txt.
- If Unity says "No valid Unity Editor license", Unity Hub must be running and signed in (it is an MSIX app: `shell:AppsFolder\UnityTechnologies.UnityHub_2vrhnee42bhxm!UnityHub`).
- Not yet tried on the iPhone: the ultra-wide camera, the 8-way search, jump and squat thresholds, the hand cursor, speed, AirPlay delay. Ask Mario for pokret-log.txt if something is wrong.
- Keeper delay in the editor test is about 200 ms (smoothing plus tracking).
- Jump/sideways strength (`KeeperRig` sidewaysGain, lift) may need tuning for a real player at 2-3 m.
- If Unity says "No valid Unity Editor license": Unity Hub > Licenses > Refresh.
- Text on the shirts is slightly distorted, and the boots are plain shapes.
- `Assets/save scene.unity` is an empty scene saved by accident; Mario may delete it.

## Next steps, in order
1. Mario tries the new build; tune tracking and difficulty from his feedback.
2. Better keeper moves (dive animation blended with the body), replays, sound files (CC0).
3. Volleyball, athletics.

The earlier web prototype (`mariojur/pokret-arena`) is for reference only; Mario did not like its look.
