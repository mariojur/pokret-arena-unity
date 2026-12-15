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

## Project
- Unity 6000.7.0f1, URP, Input System.
- Before opening a fresh clone, run `bash Tools/fetch-mediapipe.sh`: the MediaPipe package (290 MB) is not in git.
- `Assets/Scripts/Pose`: camera, MediaPipe pose tracking, smoothing, mirrored avatar. Scene `PoseTest`.
- `Assets/Scripts/LookTest`, `Assets/Editor/LookTest`: scene `LookTest` (stadium, shooter, goalkeeper), a preview of the look. Players do not react to the camera yet.
- Both scenes are generated. Change the code in `Assets/Editor` and rerun the menu `Pokret Arena`, or manual scene edits are lost.
- `Tools/make-text-textures.ps1` draws the shirts and ad boards.
- `Assets/ThirdParty`: Quaternius characters and animations, Poly Haven sky, all CC0.

## Driving the open editor
`node Tools/mcp-call.cjs '[["execute_menu_item",{"menuPath":"Assets/Refresh"}],["wait",20]]'`
- Refresh after changing files; the editor does not notice them in the background.
- After a recompile or entering Play mode, use a new call: the connection drops, and "Play" may report a timeout although it worked.

## iPhone build (no Mac)
`.github/workflows/ios.yml`, started by hand: GameCI exports the Xcode project, a macOS runner builds an unsigned `.ipa`.
Mario installs it with Sideloadly and a free Apple ID; it expires after 7 days.
Mario adds the secrets `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD` on GitHub himself.

## Not verified yet
- The iOS workflow has never run, and nothing has run on a real iPhone (camera rotation included).
- Tracking of a standing person, legs included, is not confirmed. Jumps are not detected.

## Next
1. Push, then get the iOS build working.
2. Penalties in full quality, jump detection included.
3. Hand-cursor menus.
4. Volleyball, athletics, main menu.

The earlier web prototype (`mariojur/pokret-arena`) is for reference only; Mario did not like its look.
