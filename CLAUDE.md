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
4. Without a webcam: menu `Pokret Arena/Test: simulirani igrač (bez kamere)` adds a fake player; `Snimi sliku igre` saves a screenshot (only with the fake player).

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
- Body tracking. `PoseTracker` is one object for the whole app: rear camera by default, front/back switch saved in PlayerPrefs, and it turns the picture by itself when the player shows upside down or sideways (saved per camera). A "lijevo-desno" switch fixes mirrored cameras.
- Main menu with the hand cursor: Penali, camera, left-right, info overlay.
- Penali: player is the keeper (arms by IK, step sideways, jump, squat), 10 shots getting faster and more curved, saves by hand and body, crowd and sounds, score, results with "Igraj ponovo" / "Izbornik", calibration "stani da te kamera vidi cijelog".
- iOS build works (GitHub Actions, "iPhone app"); Mario installs with Sideloadly. The iPhone needs Developer Mode.

## Last worked on
18.12.: Mario's first iPhone test showed the person upside down, no front camera, only a dummy. Fixed with the above and pushed; tested in the editor with the fake player only.

## Known problems and unknowns
- Not yet tried on the iPhone: automatic turning of the picture, jump and squat thresholds, the hand cursor, speed, AirPlay delay.
- Jump/sideways strength (`KeeperRig` sidewaysGain, lift) may need tuning for a real player at 2-3 m.
- If Unity says "No valid Unity Editor license": Unity Hub > Licenses > Refresh.
- Text on the shirts is slightly distorted, and the boots are plain shapes.
- `Assets/save scene.unity` is an empty scene saved by accident; Mario may delete it.

## Next steps, in order
1. Mario tries the new build; tune tracking and difficulty from his feedback.
2. Better keeper moves (dive animation blended with the body), replays, sound files (CC0).
3. Volleyball, athletics.

The earlier web prototype (`mariojur/pokret-arena`) is for reference only; Mario did not like its look.
