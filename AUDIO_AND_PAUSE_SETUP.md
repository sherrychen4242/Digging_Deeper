# Audio And Pause Setup

The audio system has three reusable parts:

- `GameAudioCatalog` holds every music and sound-effect clip in one asset.
- `AudioManager` persists from the MainMenu through MainGame and Garden, selects scene music automatically, stores the two volume settings locally, and plays UI interaction sounds globally.
- `PauseMenuController` opens a settings panel, binds its controls, and can pause gameplay.

## 1. Create The Audio Catalog

1. Import the music and sound-effect files into the project.
2. In the Project window, choose `Assets > Create > Digging Deeper > Audio > Audio Catalog`.
3. Name the asset `GameAudioCatalog`.
4. Select the asset. It automatically creates one `Audio Cues` entry for every cue below. If an entry is missing after adding a new cue in code, use the asset context menu `Add Missing Audio Cues`.
5. Assign an imported `AudioClip` to each entry. Use `Volume` for that clip's relative loudness and `Pitch Variation` only for effects that should vary slightly.

| Catalog cue | Assign this clip |
| --- | --- |
| `MainMenuMusic` | MainMenu background music |
| `MainGameMusic` | MainGame background music |
| `GardenMusic` | Garden scene background music |
| `UiButtonClick` | Button click |
| `UiToggle` | Toggle interaction |
| `WormMovement` | Worm movement loop |
| `WormJump` | Worm jump |
| `WormDigging` | Worm digs a ground cube |
| `WormShooting` | Worm shoots earth debris |
| `WormPickupEarthDebris` | Worm picks up earth debris |
| `WormPickupWater` | Worm picks up water |
| `WormPickupCrystal` | Worm picks up a crystal |
| `WormGotHit` | Worm loses HP |
| `EnemyGotHit` | Enemy loses HP |
| `EnemyDie` | Enemy dies |
| `EnemyAttack` | Enemy attacks a player |
| `EnemyJump` | Enemy jumps |
| `PlayerWormDie` | Player worm dies |
| `PlayerWormRespawned` | Player worm respawns |
| `PlayerAnsweredCorrectly` | Correct answer |
| `PlayerAnsweredIncorrectly` | Incorrect answer |
| `QuestionAppeared` | Question becomes visible |
| `QuestionCountdown` | Question countdown tick |
| `GameFinished` | A player picks up the treasure |

## 2. Add The Persistent Audio Manager

1. Open `Assets/Scenes/MainMenu.unity`.
2. Create an empty root GameObject named `Audio Manager` and add `AudioManager`.
3. Assign `GameAudioCatalog` to its `Audio Catalog` field.
4. Leave the Music Source, Looping Sound Effect Source, and Sound Effect Sources fields empty unless you want to provide your own AudioSources. The manager creates a 2D music source, one looping SFX source, and an eight-source one-shot pool at runtime.
5. Keep the default `Scene Music Cues` entries for `MainMenu`, `MainGame`, and `Garden`. Add another row here when a future scene needs its own music.

`AudioManager` uses `DontDestroyOnLoad`, loops its scene music, and uses PlayerPrefs to remember Music and Sound Effects volumes separately.

## 3. Create The MainGame Pause Menu

1. Open `Assets/Scenes/MainGame.unity` and find its Canvas. Create a panel under that Canvas named `Pause Menu Panel`; give it a background, a `Resume` Button, a `Music Volume` Slider, and a `Sound Effects Volume` Slider.
2. Set the panel inactive in the hierarchy so it starts hidden.
3. Create an empty active GameObject beside the panel, such as `Pause Menu Controller`, and add `PauseMenuController`. Do not put this controller on the inactive panel itself.
4. Assign the panel to `Pause Menu Panel`, the Resume button to `Close Button`, and the two sliders to their matching volume fields.
5. Leave `Pause Gameplay When Open` and `Allow Keyboard Toggle` enabled. Players can use `Escape` to open or resume the menu.
6. Do not add Inspector `On Click` or Slider `On Value Changed` events. The controller binds these controls itself.

The controller pauses with `Time.timeScale = 0`, releases the cursor, blocks player movement and voxel actions, then restores the previous cursor and time state when the panel closes. It does not open over the match summary.

## 4. Reuse The Panel From The MainMenu Settings Button

1. Open `Assets/Scenes/MainMenu.unity` and create a settings panel under its Canvas with the same two sliders and a `Close` Button. Set this panel inactive.
2. Create an active `Main Menu Settings Controller` GameObject and add `PauseMenuController`.
3. Assign the new panel to `Pause Menu Panel`.
4. Drag the existing MainMenu Settings button into `Open Button`.
5. Drag the settings panel's Close button into `Close Button`, then assign both sliders.
6. Disable `Pause Gameplay When Open`; MainMenu has no gameplay to pause. Disable `Allow Keyboard Toggle` too unless you want Escape to open the settings panel there.
7. Do not add Inspector events. The component handles the existing settings button and all controls at runtime.

Use a separate `PauseMenuController` in MainGame and MainMenu because each scene owns its own Canvas and panel references. Both controllers read and update the same persistent `AudioManager` volume values.

## 5. UI Interaction Sounds

No per-control setup is needed. `AudioManager` automatically subscribes to every standard Unity UI `Button` and `Toggle` in loaded scenes, including controls created at runtime. Every button click plays `UiButtonClick`, and every toggle value change plays `UiToggle`.

Keep `Play UI Interaction Sounds` enabled on `AudioManager`. The manager refreshes its UI listeners automatically after scene loads and while the game runs, so newly created UI controls are covered too.

## 6. Gameplay Audio Behavior

No additional Inspector hookups are needed for MainGame sound effects. The game now invokes the appropriate cue after confirmed digging, shooting, pickups, player damage, player death/respawn, enemy damage/death/attack/jump, quiz display/results, and match completion. Player-specific actions play only for the owning player; enemy actions and match completion are synchronized for every player.

Question countdown ticks use `QuestionPlayerPanel > Countdown Sound Start Seconds`, which defaults to the final five seconds. Increase it to play from earlier in the question, or set it to `0` to disable countdown ticks.