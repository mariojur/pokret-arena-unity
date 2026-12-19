# Pokret Arena

Motion-controlled 3D games: the phone camera tracks the whole body and the picture goes to the TV.
Talk to Mario in simple Croatian, step by step. Code and comments are in English.

## Goal and rules
- Mario wants it to look professional: NO neon, no glow, no stick figures (19.12. evening: "ne želim taj neon ... a ne jebeni stickman"). Real skinned 3D people, real hands, real CC0 models and textures, natural daylight.
- Nine body games in a bright, sunny family look (Mario's concept images, 19.12.: teal, orange, mint, frosted white glass panels, outdoor scenes): Voćni rez (slice fruit), Boks meč (punch pads in a beach ring), Zid ide (fit through a hole in a wall, 1 or 2 players), Ritam poza (poses on the beat), Tenis, Mjehurići (pop bubbles), Sprint 100 m (run on the spot), Skok u dalj (run, then jump), Odbojka (beach volleyball). Mario dropped football.
- The genre is family games with body tracking, but everything must be original: no names, characters or looks copied from other games (Kinect, Nex Playground, KINHANK, Wooshi, Fruit Ninja, Beat Saber, Just Dance...).
- Target: iPhone 14 Pro Max under the TV, landscape, AirPlay mirroring.
- The player never touches the phone: menus use a hand cursor (hold the hand on a button).
- Everything must be free. The repository is public, so commit only assets that may be redistributed (CC0). Do not commit Mixamo or Asset Store files.
- Never commit credentials, Unity licence files or `Screenshots/` (may contain the camera image).

## Running it
1. Fresh clone only: `bash Tools/fetch-mediapipe.sh` (Git Bash). The MediaPipe package (290 MB) is not in git.
2. Open the folder in Unity Hub with Unity 6000.7.0f1. Unity Hub must be running and signed in, or Unity says "No valid Unity Editor license" (it is an MSIX app: `shell:AppsFolder\UnityTechnologies.UnityHub_2vrhnee42bhxm!UnityHub`).
3. Open `Assets/Scenes/MainMenu` and press Play.
4. Menu `Pokret Arena/Složi igre (izbornik i arkade)` rebuilds the menu and game scenes and the build list. The scenes hold only camera and systems; the games build everything else in code.
5. Without a webcam: `Pokret Arena/Test: simulirani igrač (bez kamere)`, press Play, then `Test: arkada <Igra>` (Rez, Boks, Zid, Ritam, Tenis, Mjehurici, Sprint, Skok, Odbojka): the game's own bot plays a 25 s round; the result is in `Temp/arcade-test-<Igra>.txt`, pictures in `Screenshots/`. Also `Zid2` (two simulated players) and `RitamMiran`/`ZidMiran`/`RezMiran`/`MjehuriciMiran` (standing still must not score). `Test: izbornik` takes a picture of every menu page.
6. Older tracking tests: `Test: otpornost praćenja (slika)`, `Test: kamere (prava kamera)`, `Test: orijentacija (8 slučajeva)` (need `Test: napravi sliku osobe` first; `Test: makni sliku osobe` goes back to the camera).

## Technology and code
Unity 6 with URP, MediaPipe Pose (MediaPipeUnityPlugin 0.16.3), MCP Unity for driving the editor.
- `Assets/Scripts/Pose`: camera, pose tracking (`PoseTracker`, one for the whole app, can follow 2 people), simulator, log file.
- `Assets/Scripts/Arcade`: the games.
  - `BodySpace`: the player's joints in metres from the camera picture, scaled by the torso; world +x is the player's right, the player looks to +z. `Hand`, `HandSpeed`, `ForwardSpeed` (punch towards the camera, from MediaPipe depth), `Rise` (jump/duck).
  - `ArcadeGame`: shared flow (start card, countdown, timed round, pause when the player leaves, results, best score), pop-ups, flash, shake. Each game fills in `Build`, `OnRoundStart`, `OnPlay` and a test bot (`IBotGame`, `IMultiBot`).
  - `ArcadeStage` (camera, daylight, colour grading without bloom; `Theme.Sunny(place)` builds an `Outdoor` place: Beach, Garden or Track; the old neon stage is gone).
  - `PlayerAvatar`: the player. `Style.Character` (third-person games: Zid, Ritam, Sprint, Skok) moves a real Quaternius character (`PoseCharacter`: each limb bone turned to the tracked limb, hips and spine follow, a soft tint and dots at hands/feet for pose feedback). `Style.Hands` (first-person games: Rez, Boks, Mjehurići, Tenis, Odbojka; camera at (0, 1.7, -1.1)) shows hands with fingers, `Gear.Gloves` red leather boxing gloves, `Gear.Racket` a racket in the right hand; hands below hip height are hidden.
  - The people are built into the scenes by `ArcadeSetup` (`PlayerCharacters`, `Opponents`: "Player Character", "Player Character 2", "Opponent 1..n", dressed with `LookTestSetup.BuildPlayer`, clothes meshes shared per model in `Assets/Meshes/LookTest/Kit Male|Kit Female`). Games take them with `ArcadeGame.TakeCharacter`/`Opponent`; `Runner.Wrap` makes a rival from one (sprint, volleyball). Rebuild scenes after changing them.
  - `Props`: Poly Haven CC0 models and textures in `Assets/Resources/PolyHaven` (fruit, shrubs, fern; sand, grass, running-track textures), `Props.Place`, `Props.Ground`, `Props.UpperHalf` (cut fruit). `Assets/Editor/PolyHavenImport.cs` sets import settings and makes their materials (also run by `Složi igre`).
  - `Neon` (shared materials and meshes; the name is old, everything is daylight now), `ArcadeSfx` (sounds and music made in code), `Sparks`.
  - `ArcadeMenu` + `GameCatalog` (the list of games, tabs, records, level): home, game carousel, settings (camera, calibration, sound, difficulty `Prefs.Pace`), help, profile.
  - Games: `SliceGame` (+ `Fruit`), `BoxGame`, `WallGame` (+ `WallShape`: poses, hole, fit), `RhythmGame`, `TennisGame`, `BubbleGame`, `SprintGame` and `JumpGame` (+ `RunMeter`: running on the spot from knee lifts, arm pumping as a fallback; `Runner`: a simple animated figure), `VolleyGame`. Bots implement `IBotGame`, leg games also `IBotLegs`.
- `Assets/Scripts/UI/Look.cs`: the bright look kit (palette, Roboto font, glass panels, pills, HUD pills, line icons drawn in code); `GameArt` draws the game card pictures.
- `Assets/Scripts/UI`: hand cursor (pulled towards nearby buttons), screen building, info overlay.
- `Assets/Scripts/Game`: the old football game (Penali); out of the menu and the build. `Pokret Arena/Stari Penali: složi scenu` still builds it.
- `Assets/Editor`: `ArcadeSetup` (arcade scenes and materials), `GameSetup` (old football and test menus), `PoseTestSetup` (project and iOS settings).

## Driving the open editor
`node Tools/mcp-call.cjs '[["execute_menu_item",{"menuPath":"Assets/Refresh"}],["wait",20]]'`
- Refresh after changing files; the editor does not notice them in the background.
- After a recompile or entering Play mode, use a new call: the connection drops, and "Play" may report a timeout although it worked.

## iPhone build (no Mac)
`.github/workflows/ios.yml`, started by hand: GameCI exports the Xcode project, a macOS runner builds an unsigned `.ipa`.
Mario installs it with Sideloadly and a free Apple ID; it expires after 7 days. The iPhone needs Developer Mode.
Mario adds the secrets `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD` on GitHub himself.

## Done
- Tracking: camera choice (rear ultra-wide default, rear wide, front), 8-way picture orientation search remembered per camera, watchdogs that restart a stopped camera or tracking, log file `pokret-log.txt` (Files > Na mom iPhoneu > Pokret Arena).
- Menu and all nine games in the bright look, each tested in the editor with a simulated player (all 4/4, about 60 FPS, no errors).
- Zid ide for two players: the tracker looks for 2 people only in this game, keeps each in their place by hip position; the screen splits.

## Last worked on
19.12. (night): after Mario said the games looked like neon stick figures: before/after pictures on branch `preview-shots` (`Preview/before`, `Preview/after`); removed the neon stage and bloom; real Quaternius characters moved by the pose; first-person hands, gloves, racket; real rivals (tennis, boxing partner, volleyball, sprint, people showing the rhythm poses); Poly Haven fruit with cut halves, shrubs, ferns, sand/grass/track textures; stadium seats instead of ball crowd.

19.12. (evening): the bright look after Mario's concept images: 9c208b9 (look kit, home, game selection, settings, help, profile), 4e76a71 (the five games restyled), 05ccce9 Mjehurići, 0985235 Sprint 100 m, 6e29ff6 Skok u dalj, 145848e Odbojka.

Earlier:
19.12.: Mario tried the football build: arms worked, legs/steps felt bad, the goal too wide, and he disliked the graphics and football. He asked for the five games above (and sent a Wooshi video showing a split-screen wall game for two as inspiration). Built and pushed: dc259d1 (menu, slicing), 2c35ae1 (boxing), 9e1fdcf (wall, 2 players), 90cea6c (rhythm), then tennis.

## Known problems and unknowns
- Nothing of the arcade games has run on the iPhone yet: speed of the outdoor scenes (shadows, many shapes), two-person tracking cost, whether punches towards the camera are seen (MediaPipe depth), the hit timing of tennis and volleyball.
- Sprint and long jump need the knees seen; Mario said in football the legs were not well tracked. `RunMeter` falls back to arm pumping; tune `KneeUp`/`KneeDown` and the jump threshold `JumpGame.JumpRise` from real play.
- The simulated player cannot lean or bend elbows; real players will score differently. Thresholds to tune from Mario's play: `SliceGame.CutSpeed`, `BoxGame` punch speeds, `WallShape.Fit`, tennis hit window.
- `PoseCharacter` is tuned only with the simulated player; with real tracking check that arms/legs bend the right way and the character does not twist. Six or seven skinned people are in some scenes: check speed on the iPhone.
- `Assets/save scene.unity` is an empty scene saved by accident; Mario may delete it.

## Next steps, in order
1. Mario tries the build; tune from his feedback and `pokret-log.txt`.
2. Polish: screen transitions, menu tiles that open from where they were chosen, more sounds, a short how-to animation per game.
3. Two players also in other games (boxing, rhythm).
