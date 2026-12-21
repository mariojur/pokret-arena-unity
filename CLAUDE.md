# Pokret Arena

Motion-controlled 3D games: the phone camera tracks the whole body and the picture goes to the TV.
Talk to Mario in simple Croatian, step by step. Code and comments are in English.

## Goal and rules
- Mario wants it to look professional: NO neon, no glow, no stick figures (19.12. evening: "ne želim taj neon ... a ne jebeni stickman"). Real skinned 3D people, real hands, real CC0 models and textures, natural daylight.
- Mario's priorities (20.12.), in order: precise reliable tracking; under 100 ms latency at 60 fps; stable tracking of 2 players; fluid animation; graphics; fun competitive play; no crashes. He chose to stay on the iPhone (no PC version).
- 20.12. evening Mario said "završi kompletno igricu", then we test and fix bugs together. The menu has 18 games, all for 1 or 2 players (`GameCatalog.Games`, scene names in brackets): Boks meč (Boks), Voćni rez (Rez), Sprint 100 m (Sprint), Skok u dalj (Skok), Skok u vis (SkokVis), Prepone (Prepone), Odbojka na pijesku (Odbojka), Tenis (Tenis), Stolni tenis (StolniTenis), Nogometni izazov (Nogomet), Plesni dvoboj (Ritam), Brzi refleksi (Izbjegni), Refleksi (Refleksi, ends with a bubble round), Gađanje meta (Gadanje), Pod je lava (Lava), Staza s preprekama (Staza), Rijeka (Rijeka), Zid ide (Zid). Only Mjehurići is hidden. All in a bright, sunny family look (teal, orange, mint, frosted white glass panels, outdoor scenes).
- Modes (`Session`, `ArcadeMenuModes`): Igrač protiv igrača (1 na 1), Suradnja (team score), Turnir, Party (several games in a row), Izazovi (daily targets), Utrka s vremenom (faster pace). Player profiles with a character creator (`Profiles`, `CharacterStyle`), names used in all results, a crown on the winner (`Crown`).
- Pod je lava has no depth camera: forward/back is estimated from where the ankles are in the picture and how wide the shoulders look, calibrated at a middle, front and back spot at the start. In the simulator the estimate is off by about 0.01 m; with a real camera expect much worse: tune from Mario's play. If the calibration sees no difference, depth is switched off and only left/right counts.
- The genre is family games with body tracking, but everything must be original: no names, characters or looks copied from other games (Kinect, Nex Playground, KINHANK, Wooshi, Fruit Ninja, Beat Saber, Just Dance...).
- Target: iPhone 14 Pro Max under the TV, landscape, AirPlay mirroring.
- The player never touches the phone: menus use a hand cursor (hold the hand on a button, or close the open hand into a fist = click).
- Gestures (Mario, 19.12.): both hands above the head for 1 s = start a round; both hands up held 2 s in play = pause menu (3.5 s in Zid and Ritam, whose poses use both hands up). The first start on a camera then asks "digni samo DESNU ruku" to check left and right (skipped after 8 s).
- Everything must be free. The repository is public, so commit only assets that may be redistributed (CC0). Do not commit Mixamo or Asset Store files.
- Never commit credentials, Unity licence files or `Screenshots/` (may contain the camera image).

## Running it
1. Fresh clone only: `bash Tools/fetch-mediapipe.sh` (Git Bash). The MediaPipe package (290 MB) is not in git.
2. Open the folder in Unity Hub with Unity 6000.7.0f1. Unity Hub must be running and signed in, or Unity says "No valid Unity Editor license" (it is an MSIX app: `shell:AppsFolder\UnityTechnologies.UnityHub_2vrhnee42bhxm!UnityHub`).
3. Open `Assets/Scenes/MainMenu` and press Play.
4. Menu `Pokret Arena/Složi igre (izbornik i arkade)` rebuilds the menu and game scenes and the build list. The scenes hold only camera and systems; the games build everything else in code.
5. `Test: geste` (both hands start, right-hand side check with a normal and a mirror-image camera, pause, fist click, recording and replay): result in `Temp/gesture-test.txt`.
6. Without a webcam: `Pokret Arena/Test: simulirani igrač (bez kamere)`, press Play, then `Test: praćenje dvoje (redoslijed, prolazak, odlazak)` (people tracker: order, crossing, leaving, wrist glitch; `Temp/people-test.txt`), `Test: arkada Boks2/Rez2/Sprint2` (two simulated players, the identity of each checked every frame, both bodies on screen) and `Test: arkada <Igra>` (every game scene; also `<Igra>2` for two simulated players and `<Igra>Miran` for standing still): the game's own bot plays a 25 s round; the result is in `Temp/arcade-test-<Igra>.txt`, pictures in `Screenshots/`. Also `Zid2` (two simulated players) and `RitamMiran`/`ZidMiran`/`RezMiran`/`MjehuriciMiran` (standing still must not score). `Test: izbornik` takes a picture of every menu page.
7. Older tracking tests: `Test: otpornost praćenja (slika)`, `Test: kamere (prava kamera)`, `Test: orijentacija (8 slučajeva)` (need `Test: napravi sliku osobe` first; `Test: makni sliku osobe` goes back to the camera).

## Technology and code
Unity 6 with URP, MediaPipe Pose (MediaPipeUnityPlugin 0.16.3), MCP Unity for driving the editor.
- `Assets/Scripts/Pose`: camera, pose tracking (`PoseTracker`, one for the whole app, can follow 2 people), simulator, log file.
  - Two trackers behind `PoseTracker`: MediaPipe (the default everywhere since 20.12., always looking for 2 people) and Apple ARKit body tracking (`AppleBodySource`, iPhone only, `#if UNITY_IOS`, a setting, off by default: one person only, rear camera only; the log says why it fails). Settings switch "PRAĆENJE: APPLE / MEDIAPIPE" (`pose.engine2`).
  - `PeopleTracker` (pure logic, inside `PoseTracker.People`): 2 slots; matching with predicted positions (a crossing keeps the slots), player 1 = the one on the left (reorder after 1.2 s, only outside a round: `AllowReorder`; `PutInOrder` at the round start), player 2 moves up when player 1 has gone for 0.6 s, coming and leaving logged; One Euro filter on every joint; bones measured over the first 24 good frames and joints that make a bone too long held back (max 12 frames). `PoseTracker.Body/Body2` are slot 0/1.
  - Model: lite (`pose_landmarker_lite.bytes`, default, about twice as fast) or full, setting MODEL (`pose.model`). GPU tried again with `pose.gpu2`. Not measured on the iPhone yet: check the log line `[Pose] MediaPipe ... model, GPU/CPU` and the latency.
  - `DebugOverlay`: a big line at the bottom left, on by default (setting BROJAČ, `debug.stats`): tracking fps, picture fps, estimated latency (green under 100 ms).
  - `PlayersView`: the mirrored camera picture with both skeletons and "IGRAČ 1/2" labels (start card of every game, camera settings).
  - ARKit: XR settings in `Assets/XR` (ARKit loader, not started with the app) are made by `Assets/Editor/AppleTrackingSetup.cs`.
  - Left and right: a person looks upright in a picture and in its mirror image, so the orientation search can lock a mirror image. `FixSidesFromRaisedRightHand` (right hand only up) sets `SwapSides`; `SidesUnchecked` asks for it per camera and orientation.
  - MediaPipe on the GPU is tried once on the iPhone; a crash or a stall while trying falls back to the CPU for good (`pose.gpu2`).
  - `HandPose`: open hand / fist from MediaPipe's hand model (`StreamingAssets/hand_landmarker.bytes`, Apache 2.0) on a square cut around the pointing wrist, only while the cursor shows.
  - `PoseRecorder`: the last 5 minutes of joints (numbers only, no pictures) into `pokret-snimka-<date>.json` next to the log (Files on the iPhone), saved at round end. `Test: reproduciraj snimku pokreta…` plays one into a running game (`PoseReplay`). The log writes a `moves` line every second: tracker, fps, latency, how well wrists/knees/ankles are seen, and the moves the games recognised.
- `Assets/Scripts/Arcade`: the games.
  - `BodySpace`: the player's joints in metres from the camera picture, scaled by the torso; world +x is the player's right, the player looks to +z. `Hand`, `HandSpeed`, `ForwardSpeed` (punch towards the camera, from MediaPipe depth), `Rise` (jump/duck).
  - `ArcadeGame`: shared flow (start card, countdown, timed round, pause when the player leaves, results, best score), pop-ups, flash, shake. Each game fills in `Build`, `OnRoundStart`, `OnPlay` and a test bot (`IBotGame`, `IMultiBot`, `BotDriver`). Games with `TwoPlayers`: each player joins with both hands up for 0.6 s, the round starts when everyone seen has joined; `BodyOf(p)`, `AvatarOf(p)`, `AddScore(p, ...)`, `Winner()`, `TwoPlayerResult()`. Player 1 blue, player 2 coral everywhere.
  - Boks for two is `BoxVersus.cs` (partial of `BoxGame`): straight (towards the camera) and hook punches, head/body, guard, slip/duck/step, energy, K.O.; every punch and its outcome is in the log (`[Box] P1 ...`). For one player, misses at pads are logged with the nearest distance and speed.
  - `ArcadeStage` (camera, daylight, colour grading without bloom; `Theme.Sunny(place)` builds an `Outdoor` place: Beach, Garden, Track, or `Arena`: the indoor boxing hall in `Arena.cs` with tiered seats and a crowd made of a few combined meshes that bounce on `ArcadeSfx.Cheer` (`Arena.Excite`), a lighting truss with spots over the ring, our own "POKRET ARENA" banners, dim but not black for the phone).
  - Boks rounds are `BoxRounds.cs`: 3 rounds with a bell and short breaks; alone, each round the partner has a style (TEHNIČAR, NAPADAČ, BRANIČ) that changes the targets; chains of alternating hands ("1-2!"), "BRZO!" for fast punches, accuracy and speed in the results; the winner by K.O., rounds, then points; the partner falls or celebrates at the end.
  - Voćni rez: wave patterns (rows, fast, big fruit needing two cuts, cactus rows), a multiplier from the combo, an 8 s "ZAVRŠNICA" x2 at the end; for two each player cuts only on their own side, the golden middle strip can be stolen by both (+10).
  - Sprint: two heats and a FINALE, each with "NA MJESTA", "POZOR" and the gun after a random wait; two steps before the gun = false start (horn, -50, start again); finishes within 0.15 s = photo finish; a speed gauge; the record shown in the distance pill; for two the final decides the winner.
  - `PoseCharacter` smoothing: `BodySpace.Shown` glides each joint to the tracked one every frame (60 fps from 30 fps tracking), per-limb weights blend lost limbs back to the rest pose, knee and ankle depth from the leg length, elbows and knees cannot bend backwards, the lowest foot kept on the floor (`FloorGap`; not while jumping). `ArcadeTest` checks "characters move smoothly" (no bone turn over 60° in a frame, feet on the floor).
  - Sounds made in code (`ArcadeSfx`): bell, gun, horn, a crowd loop (`ArcadeSfx.Crowd(volume)`) and cheers, four punch sounds (jab, cross, hook, body), a brass sting. No recorded or copied audio.
  - `PlayerAvatar`: the player. `Style.Character` (third-person games: Zid, Ritam, Sprint, Skok) moves a realistic person (`PoseCharacter`: each limb bone turned to the tracked limb, never faster than 1700° a second, hips and spine follow, a soft tint and dots at hands/feet for pose feedback). `Style.Hands` (first-person games: Rez, Boks, Mjehurići, Tenis, Odbojka; camera at (0, 1.7, -1.1)) shows real hands (`RealHands`, `Resources/Arcade/Hands`), `Gear.Gloves` red leather boxing gloves, `Gear.Racket` a racket in the right hand; hands below hip height are hidden.
  - The people are built into the scenes by `ArcadeSetup` (`PlayerCharacters`, `Opponents`: "Player Character", "Player Character 2", "Opponent 1..n", copies of `Assets/Models/People/Male|Female.prefab`; `PersonSkins` holds the look of the ones without a profile). Games take them with `ArcadeGame.TakeCharacter`/`Opponent`; `Runner.Wrap` makes a rival from one (sprint, volleyball). Rebuild scenes after changing them.
  - The realistic people are made by `Assets/Editor/HumanBuilder.cs` from MakeHuman's CC0 data (raw files in `Library/MakeHuman`, not in git; see `Assets/Models/People/README.md`): about 32 thousand triangles each, parts named Body, Jersey, Shorts, Socks, Boots, Eyes, Eyebrows, Lashes, "Hair:<file>" as `CharacterStyle` expects. `Snimi realistične ljude` takes pictures of them (`Screenshots/People.png`). The animation clips look towards -z, so people rest looking towards -z too. The old Quaternius bodies are used only by the old football game; its animations are still used.
  - `Scenery` (sea with waves and sun glitter, palms, stones, mountain ridges, islands), `Surf` (foam at the shore), `Crowd` (cheap seated people), `SlowMotion` (K.O., the sprint finish for one player).
  - `Props`: Poly Haven CC0 models and textures in `Assets/Resources/PolyHaven` (fruit, shrubs, fern; sand, grass, running-track textures), `Props.Place`, `Props.Ground`, `Props.UpperHalf` (cut fruit). `Assets/Editor/PolyHavenImport.cs` sets import settings and makes their materials (also run by `Složi igre`).
  - `Neon` (shared materials and meshes; the name is old, everything is daylight now), `ArcadeSfx` (sounds and music made in code), `Sparks`.
  - `ArcadeMenu` + `GameCatalog` (the list of games, tabs, records, level): home, game carousel, settings (camera, calibration, sound, difficulty `Prefs.Pace`, graphics NISKA/SREDNJA/VISOKA in `GraphicsLevel`: render scale, shadows, MSAA, fewer sparks), help, profile.
  - `SceneFade`: every move between menu and games fades through deep teal. `ArcadeGame.Guard`: an exception in a game's code is logged and the game goes on; after many in a row the round ends instead of freezing.
  - Each newer game has its own sounds (`ArcadeSfx`: Kick, Whistle, Click, Splash, Sizzle, Chime, Fanfare, and `Ambience` loops Stream and Bubbling). There is no spoken announcer: no voice recording or speech synthesis that may be redistributed; the calls are big on-screen banners with a crowd cheer.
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
21.12. (day): Mario said "ajde ti kreni doradivati grafiku" and allowed the MakeHuman files. Realistic people and hands in every game, new light and sky per place, sea, palms, mountains, stadium and boxing crowd, dust and water drops, slow motion at the K.O. Fixed on the way: forearms that flipped for a frame, player 1 and 2 exchanged in Zid for two, the character in "Moj lik" with its back to the player. Tested only in the editor with simulated players. Not done: baked light and reflection probes (the places are built in code at the start, so there is nothing to bake yet); a sky picture per place and real CC0 props (they need more downloads, which Mario has not been asked about); motion blur.

21.12. (night): Mario said "završi kompletno igricu" and added Brzi refleksi and Pod je lava. Built in phases: profiles, character creator and play modes; Skok u dalj, Odbojka, Tenis, Plesni dvoboj for two; ten new games (Brzi refleksi, Pod je lava, Skok u vis, Prepone, Nogometni izazov, Stolni tenis, Gađanje meta, Refleksi, Staza s preprekama, Rijeka); sounds per game, screen fades, the graphics setting, crash guard; an open park place for the new outdoor games; arms straight up no longer flip (`PoseCharacter`). Every game passed its editor tests for 1 player, 2 simulated players and standing still; the modes test 9/9. Nothing tested on the iPhone or with a real camera yet.

20.12. (evening): Mario said "nastavi" on the plan: smoother avatars (glide to 60 fps, joints bend one way, feet on the floor, lost limbs blend back); Boks with 3 rounds, partner styles, combos, speed and accuracy, winner screen; Voćni rez with waves, big fruit, sides and a middle strip for two, multiplier and finale; Sprint with heats, start gun, false start, photo finish, final and speed gauge; crowd, bell, gun and punch sounds; the indoor boxing arena. Tested only in the editor with one and two simulated players.

20.12.: Mario stays on the iPhone. MediaPipe back as the default with 2 people, `PeopleTracker` (identity, filter, bone check), lite model + GPU retry, the FPS/latency line, the start card with the camera picture and both skeletons, only Boks/Rez/Sprint, all for two; Boks for two as a match. Mario reported only "boks ima bug" (no log): reviewed and logged every punch and miss. Found and fixed: player 1 had no body in Sprint and Boks (since the 19.12. look; `KitBuilder.SaveMesh` deleted the shared clothes meshes that the player's character still used, now overwritten in place). Tested only in the editor with simulated players.

19.12. (late): Mario tried 2928ea2: left and right exchanged, movement badly tracked, wants fist = click. Added the right-hand side check, both-hands start and pause, fist click, recording/replay, the per-second moves log, GPU tracking, lighter drawing on the phone, more forgiving thresholds (CutSpeed 1.15, punches 0.6/1.0 m/s and reach 0.42, wall/pose closeness, JumpRise 0.07, PopSpeed 0.35), and Apple ARKit body tracking as the iPhone default. ARKit and GPU code could not be run here (no Mac, no iPhone): check `pokret-log.txt` first.

19.12. (night): after Mario said the games looked like neon stick figures: before/after pictures on branch `preview-shots` (`Preview/before`, `Preview/after`); removed the neon stage and bloom; real Quaternius characters moved by the pose; first-person hands, gloves, racket; real rivals (tennis, boxing partner, volleyball, sprint, people showing the rhythm poses); Poly Haven fruit with cut halves, shrubs, ferns, sand/grass/track textures; stadium seats instead of ball crowd.

19.12. (evening): the bright look after Mario's concept images: 9c208b9 (look kit, home, game selection, settings, help, profile), 4e76a71 (the five games restyled), 05ccce9 Mjehurići, 0985235 Sprint 100 m, 6e29ff6 Skok u dalj, 145848e Odbojka.

Earlier:
19.12.: Mario tried the football build: arms worked, legs/steps felt bad, the goal too wide, and he disliked the graphics and football. He asked for the five games above (and sent a Wooshi video showing a split-screen wall game for two as inspiration). Built and pushed: dc259d1 (menu, slicing), 2c35ae1 (boxing), 9e1fdcf (wall, 2 players), 90cea6c (rhythm), then tennis.

## Known problems and unknowns
- Nothing of the arcade games has run on the iPhone yet: speed of the outdoor scenes (shadows, many shapes), two-person tracking cost, whether punches towards the camera are seen (MediaPipe depth), the hit timing of tennis and volleyball.
- Not measured on the iPhone: lite vs full and GPU vs CPU speed, the real latency, two people in the picture of the rear ultra-wide camera, whether punches towards the camera are seen in MediaPipe depth, real crossings of two players.
- Sprint and long jump need the knees seen; Mario said in football the legs were not well tracked. `RunMeter` falls back to arm pumping; tune `KneeUp`/`KneeDown` and the jump threshold `JumpGame.JumpRise` from real play.
- The simulated player cannot lean or bend elbows; real players will score differently. Thresholds to tune from Mario's play: `SliceGame.CutSpeed`, `BoxGame` punch speeds, `WallShape.Fit`, tennis hit window.
- `PoseCharacter` is tuned only with the simulated player; with real tracking check that arms/legs bend the right way and the character does not twist. Six or seven skinned people of 32 thousand triangles are in some scenes: check speed on the iPhone (NISKA/SREDNJA help).
- `Assets/save scene.unity` is an empty scene saved by accident; Mario may delete it.

## Next steps, in order
1. Mario tries the build; tune from his feedback and `pokret-log.txt`.
2. Polish: screen transitions, menu tiles that open from where they were chosen, more sounds, a short how-to animation per game.
3. Bring back the hidden games one by one when the three work well.
