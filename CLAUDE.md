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
3. Open `Assets/Scenes/PoseTest` (avatar mirrors the player, needs a webcam) or `Assets/Scenes/LookTest` (stadium preview) and press Play.

## Technology and code
Unity 6 with URP and the Input System, MediaPipe Pose (MediaPipeUnityPlugin 0.16.3), MCP Unity for driving the editor.
- `Assets/Scripts/Pose`: camera, pose tracking, smoothing, mirrored avatar.
- `Assets/Scripts/LookTest`: plays the penalty and takes the screenshots.
- `Assets/Editor`: generates both scenes. Change the code there and rerun the menu `Pokret Arena`; manual scene edits are lost.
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
- Body tracking with a mirrored 3D avatar. On the PC: 60 FPS, about 33 ms delay; Mario confirmed it works.
- LookTest: stadium with crowd, shooter (idle, run, kick), diving goalkeeper. 60 FPS on the PC.
- iOS settings, rear camera, correction of the rotated camera picture, build workflow.

## Last worked on
LookTest and the iOS workflow, both pushed. Waiting for Mario to create the Unity licence file (Unity Hub > Preferences > Licenses > Add > free personal license, then `C:\ProgramData\Unity\Unity_lic.ulf`), add the three secrets and run "iPhone app" under Actions.

## Known problems and unknowns
- The iOS workflow has never run. Nothing has been tried on a real iPhone: camera rotation, speed, AirPlay delay.
- Tracking of a standing person, legs included, is not confirmed. Jumps are not detected.
- LookTest is only a preview: the players do not react to the camera.
- Text on the shirts is slightly distorted, and the boots are plain shapes.
- The webcam gives only 15 FPS on the PC, probably because of poor light.
- `Assets/save scene.unity` is an empty scene saved by accident; Mario may delete it.

## Next steps, in order
1. Get the iOS build working and try it on the iPhone.
2. Penalties in full quality, controlled by the body, jump detection included.
3. Hand-cursor menus and a full-screen option.
4. Volleyball, athletics, main menu.

The earlier web prototype (`mariojur/pokret-arena`) is for reference only; Mario did not like its look.
