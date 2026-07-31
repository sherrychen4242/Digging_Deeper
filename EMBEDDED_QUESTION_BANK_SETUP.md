# Embedded Question Bank Setup

The embedded workbook is already at `Assets/StreamingAssets/QuestionBanks/EmbeddedQuestionBank.xlsx`.
Keep that relative path when building the game. Its first worksheet must keep these columns in order:

`Category`, `Question`, `Option 1`, `Option 2`, `Option 3`, `Option 4`, `Correct Answer Index`.

The implemented loader filters the workbook by category, replaces the active room question bank, and sends the filtered questions to every player through the existing Photon question-bank synchronization.
In WebGL builds, the workbook is fetched asynchronously from `StreamingAssets`, so keep it in the build output and ensure the web host serves that file.

## 1. Add The Room Button

1. Open `Assets/Scenes/MainMenu.unity` and find the joined-room panel assigned to `NetworkLauncher > Room Panel`.
2. Add a standard Unity UI Button under that panel named `Use Embedded Question Bank Button`.
3. Set its visible label to `Use Embedded Question Bank`.
4. Do not add an Inspector `On Click` event.

The runtime only shows this button to the room host.

## 2. Create The Category Modal

1. Under the Canvas, create a panel named `Embedded Question Bank Panel`. Make it a sibling of `Room Panel`, not a child of the controller object.
2. Disable the panel in the hierarchy so it starts closed.
3. Add a title, a TMP status text, `Close`, `Clear Selection`, and `Use Selected Categories` buttons.
4. Add a child named `Category Grid` with a `Grid Layout Group`. Use three columns and five rows, or any responsive layout that keeps all rows readable.
5. Create 15 standard Unity UI Toggles under the grid. Do not assign a `Toggle Group`; categories support multi-selection.
6. Label the Toggles: `Health`, `Animal`, `Plants`, `Human`, `Psychology`, `Physics`, `Chemistry`, `Art`, `Game`, `History`, `Literature`, `Music`, `Weather`, `Geography`, and `Movies`.

The modal needs no custom scripts and no Inspector event bindings on its controls.

## 3. Configure The Controller

1. Select an always-active object in `MainMenu`, preferably the existing object containing `NetworkLauncher`.
2. Add `EmbeddedQuestionBankController`.
3. In its `Panel` section, assign:
   - `Embedded Question Bank Panel`: the inactive modal root.
   - `Open Button`: `Use Embedded Question Bank Button`.
   - `Close Button`: the modal Close button.
   - `Clear Selection Button`: the modal Clear Selection button.
   - `Use Selected Categories Button`: the modal confirmation button.
   - `Selection Status Text`: the modal TMP status text.
4. Leave `Workbook Relative Path` as `QuestionBanks/EmbeddedQuestionBank.xlsx`.
5. Set `Category Toggles` to size `15`. For each row, assign the enum value and its matching Toggle exactly:

| Category | Toggle |
| --- | --- |
| `Health` | Health |
| `Animal` | Animal |
| `Plants` | Plants |
| `Human` | Human |
| `Psychology` | Psychology |
| `Physics` | Physics |
| `Chemistry` | Chemistry |
| `Art` | Art |
| `Game` | Game |
| `History` | History |
| `Literature` | Literature |
| `Music` | Music |
| `Weather` | Weather |
| `Geography` | Geography |
| `Movies` | Movies |

Leave every toggle off in the scene. The controller registers every button and toggle listener itself.

## 4. Expected Runtime Behavior

Only the room host can open and apply the selector. `Use Selected Categories` remains disabled until at least one category is selected. Applying a selection replaces any imported workbook with the matching embedded questions, stores the selected category names as Photon room properties, and updates the existing question-bank status text.

Loading a normal workbook afterward replaces the embedded bank and clears the embedded-bank room setting. With 200 questions per category, selecting $n$ categories loads $200n$ questions.

Automatic and random presentation continue to use the existing room controls. In automatic mode, the master client now receives and answers questions like every other player, has normal HP, energy, and collected-item UI, and cannot open the manual host question menu. In manual mode, the master client retains the existing host controls and unlimited-resource behavior.

## 5. Test Checklist

1. Start two clients and create a room with the first client as host.
2. Confirm only the host sees `Use Embedded Question Bank`.
3. Select `Health` and `Physics`; apply the selection and confirm the room reports `400` loaded questions.
4. Start the game with automatic presentation enabled.
5. Confirm both the host and second client receive questions, can submit answers, gain energy, and see normal HP and item HUDs.
6. Confirm the host's manual question menu is unavailable while automatic presentation is enabled.
7. Return to the room, load a normal workbook, and confirm the embedded-bank status prefix disappears.