# Garden Setup

`Garden` is in Build Settings and can run from its otherwise blank scene. It begins as a personal 10 x 10 garden and persists both crop data and unlocked land locally. The runtime supplies practical fallbacks when scene references are omitted, so the Garden remains playable while art and UI are being assembled.

## 1. Configure The Garden Manager

1. Open `Assets/Scenes/Garden.unity`.
2. Create an empty GameObject named `Garden Manager` and add `GardenGameManager`. This is optional: the scene bootstrap creates one when no manager exists.
3. Set `Starting Garden Size` to `10` and `Maximum Garden Size` to `20`.
4. Set `Expansion Size Step` to `2`, `First Expansion Crystal Cost` to `50`, and `Expansion Cost Multiplier` to `1.5` for the default five upgrades: 10, 12, 14, 16, 18, and 20.
5. Assign `Earth Cube Prefab` and `Plowed Ground Cube Prefab` when custom ground is available. Each should be one cell wide and have a collider.
6. Optionally assign `Water Bar Prefab`, `Crop Status Label Prefab`, `Garden Camera`, and `Garden Light`. A water-bar prefab may contain a world-space `Slider`; its value is updated automatically. A crop-status prefab must contain a world-space `TMP_Text` component. Both crop UI prefabs face the player camera automatically.
7. Optionally assign one non-looping particle prefab to each `Garden Action Effects` field: `Plow Particle Effect Prefab`, `Plant Particle Effect Prefab`, `Water Particle Effect Prefab`, and `Harvest Particle Effect Prefab`. Each successful action spawns its matching effect at the top of the clicked plot with an upright world rotation. See `AUDIO_AND_PAUSE_SETUP.md`, section 7, for exact prefab orientation and lifetime settings.

The manager records the unlocked size and expansion level with the same Garden save as plots, seeds, and harvested crops. An upgrade spends local `Crystals`, increases the next price by the configured multiplier, rebuilds the visible grid, and preserves every saved plot.

## 2. Configure The Local Garden Player

1. Create or select a `Garden Player Prefab`, then add `GardenLocalPlayerController` and `CharacterController` to its root. The controller is available from the Add Component menu under `Garden Local Player Controller`.
2. Optionally assign a `Garden Player Spawn Point` Transform.
3. Create an empty child on the player behind and above the worm, then assign it to `Camera Position Transform` on `GardenLocalPlayerController`. Its initial offset determines the third-person camera distance and starting angle.
4. Assign the worm child Animator to `Worm Animator`, or leave the field empty to find the first child Animator automatically. Its controller must expose the `IsMoving` bool plus `IsPlowing`, `IsPlanting`, `IsWatering`, and `IsHarvesting` triggers. The controller sets the matching trigger only after a successful plow, plant, water, or harvest action. Configure each action state to return to the normal locomotion state after one exit time so `IsMoving` resumes idle or movement normally.
5. Assign the prefab to `Garden Player Prefab` on `Garden Manager`, then tune `Garden Player Move Speed`, `Garden Interaction Distance`, and `Garden Player Boundary Padding` there.

Without a camera-position transform, the controller uses a third-person fallback behind and above the player. Use WASD or the configured Horizontal and Vertical axes to move relative to the camera, and hold the right mouse button to orbit the camera around the player. On a controller, use the right stick to move the cursor and hold the right shoulder button while moving the right stick to orbit the camera; the south face button (`A` / `Cross`) activates UI controls or selects the plot under the cursor. The camera keeps its initial distance and always looks at the player. `IsMoving` is true while movement input is present; each successful plow, plant, water, or harvest action sets its matching action trigger once. Movement is clamped to unlocked land, and plot actions only work within the configured interaction distance. See `AUDIO_AND_PAUSE_SETUP.md`, section 7, for the exact Animator transitions, garden sound assignments, and particle setup.

Hovering a plot draws a gold border, and clicking a reachable plot gives it a cyan focus border. These borders are placed above the assigned ground prefab's visible surface. The active Plow, Water, or Harvest action and the currently selected seed button also receive a cyan outline. Crop labels face the player camera and show `Needs Water`, a live countdown, or `Ready`; plant visuals scale from `Minimum Plant Scale` to full size as their growth timers progress.

## 3. Configure Crop Data

1. Create a catalog with `Assets > Create > Digging Deeper > Garden > Crop Catalog`.
2. Create crop assets with `Assets > Create > Digging Deeper > Garden > Crop`.
3. Create reusable effect assets with `Assets > Create > Digging Deeper > Garden > Effects`.
4. Add crop assets to the catalog's `Crops` list.
5. Assign the same catalog to `GardenGameManager` and `NetworkLauncher`.

Configure the starter crops as follows:

| Crop | Crop ID | Growth Duration Hours | Session Effect |
| --- | --- | ---: | --- |
| Carrot | `carrot` | `5` | Movement Speed, multiplier `1.2` |
| Corn | `corn` | `12` | Dig Range, multiplier `1.5` |
| Lettuce | `lettuce` | `1` | Health Regeneration, percent `0.01`, interval `10` |

Seed prices belong to crop assets. The fallback catalog uses 10 Crystals for carrots, 25 for corn, and 15 for lettuce. Assign a `Plant Prefab` for custom art; otherwise, a colored capsule placeholder is created. Without a catalog, the same carrot, corn, and lettuce definitions are created in memory.

## 4. Wire Garden UI Manually

Create a Canvas in the Garden scene and assign these `GardenGameManager` fields:

1. `Plow Button`, `Water Button`, `Harvest Button`, `Expand Garden Button`, and `Return Button`.
2. `Resources Text`, `Garden Size Text`, and `Status Text` using TextMeshProUGUI.
3. `Shop Button Container` and `Seed Button Container`, usually empty RectTransforms with a Vertical Layout Group.
4. Optionally assign TMP-labelled button prefabs to `Shop Button Prefab` and `Seed Button Prefab`.

No Inspector `On Click` entries are required. The manager registers all button listeners. The expansion button shows the next size and Crystal cost, then disables itself at 20 x 20. Shop buttons purchase seeds with Crystals; seed buttons choose a crop; then plow, plant, water, and harvest nearby plots in that order.

If any required UI reference is missing, the manager creates a full fallback panel with resource counts, land size, expansion, plot actions, shop, seed selection, status, and return controls.

## 5. Wire Main Menu And Room Crop Inventory

Crop selection now belongs to the joined-room panel, not the main menu. On the object containing `NetworkLauncher`, assign the shared `Garden Crop Catalog` and leave `Garden Scene Name` as `Garden` unless the scene has been renamed.

### Main Menu Login Panel

1. Open the main-menu scene and find the login/connection panel assigned to `Connection Panel` on `NetworkLauncher`.
2. Add a standard Unity UI Button as a child of that panel. Label it `Garden` and place it wherever it fits the login layout.
3. Drag that Button to `Main Menu Garden Button` in the `Main Menu Garden UI` section of `NetworkLauncher`.
4. Do not add an Inspector `On Click` event. `NetworkLauncher` registers `OpenGarden` automatically.

The main-menu button only opens the Garden scene. It does not display crops or equip any effects. Existing scenes that used the old `Garden Button` assignment retain it as `Main Menu Garden Button` automatically.

### Room Panel Toolbar

1. Find the joined-room panel assigned to `Room Panel` on `NetworkLauncher`.
2. Add a `Garden` Button at the upper-left of that panel and assign it to `Room Garden Button` in `Room Garden UI`.
3. Add an `Inventory` Button near the upper middle of the same panel and assign it to `Inventory Button`.
4. Do not add Inspector `On Click` events. The Garden button opens `Garden`; because a Photon room cannot remain active across that scene transition, it first leaves the room. The Inventory button opens the crop inventory panel.

### Crop Inventory Panel

1. Create a panel under the room panel or its Canvas, name it `Crop Inventory Panel`, and disable it in the hierarchy so it starts closed.
2. Add an optional TMP text field for the modal title and another for a short status message.
3. Add a Scroll View or another scrollable content area for the crop rows. Its content `RectTransform` should use a `Vertical Layout Group`; add a `Content Size Fitter` with `Vertical Fit` set to `Preferred Size` when using a Scroll View.
4. Drag the panel GameObject to `Crop Inventory Panel`, the content `RectTransform` to `Crop Inventory Item Container`, and the optional TMP status text to `Crop Inventory Status Text`.
5. Create a reusable row prefab with a Unity UI `Toggle` and a TMP label. Do not assign it to a `Toggle Group`: crops must support multiple selection. The runtime changes the label to include the crop name and harvested count, then instantiates one row per crop in the catalog.
6. Drag that Toggle prefab to `Crop Inventory Item Prefab`. This field is optional; without it, a readable runtime Toggle row is created for each crop.
7. Add `Confirm` and `Cancel` Buttons along the bottom of the panel. Assign them to `Crop Inventory Confirm Button` and `Crop Inventory Cancel Button`.
8. Do not add Inspector `On Click` or Toggle event entries. `NetworkLauncher` wires the buttons and generated crop rows itself.

Opening Inventory begins with the crops already equipped for the next game selected. Changes remain local to the modal until `Confirm`. Confirm atomically returns any deselected crops to the harvested inventory and reserves one harvested item for every newly selected crop. `Cancel` leaves the saved loadout untouched. The selected crop effects are consumed only after the local player spawns in `MainGame`, so an unsuccessful room start does not spend them.

### Runtime Fallbacks

Manual wiring is preferred, but missing fields remain playable during UI assembly:

- With no `Main Menu Garden Button`, a Garden button is created at the upper-left while the login/connection panel is active.
- With either room toolbar button unassigned, the fallback places Garden at the upper-left and Inventory in the upper middle of the room UI.
- If any required inventory references are missing (`Crop Inventory Panel`, `Crop Inventory Item Container`, `Crop Inventory Confirm Button`, or `Crop Inventory Cancel Button`), a complete scrollable inventory modal with Confirm and Cancel is created at runtime.
- `Crop Inventory Item Prefab` and `Crop Inventory Status Text` are optional. The fallback also creates a Canvas and EventSystem when the scene has neither.

## 6. Configure Manual Summary Exit

On the active MainGame object with `MatchSummaryOverlay`:

1. Assign its existing summary panel to `Summary Panel` and its ranking texts to the summary text fields.
2. Add a standard Unity UI Button as a child of the summary panel and label it `Return to Lobby`.
3. Drag that Button into `Return To Lobby Button` on `MatchSummaryOverlay`.

Do not add an Inspector `On Click` entry. `MatchSummaryOverlay` adds and removes its `ReturnToLobby` listener automatically. If `Return To Lobby Button` is left unassigned, the overlay creates a fallback button inside the summary panel at runtime. The match summary remains visible until that player chooses the button; choosing it restores time, leaves the Photon room, and lets the existing network manager return to the menu.

## 7. Watering, Growth, And Effects

- One Water fills a crop to 100%.
- Water falls by 10 percentage points per real 24-hour day by default. The saved UTC time advances while Garden is open, when it regains focus, and after time away.
- A crop's timer advances only while its water is above zero. If it dries while the game is closed, only the watered portion of elapsed time advances growth.
- Carrot increases local movement speed by 20% for the next game session.
- Corn increases local voxel targeting and digging range by 50% for the next game session.
- Lettuce restores 1 HP every 10 seconds while health is below the normal maximum of 100.

## 8. Add More Crops

Adding another crop that uses speed, dig range, or regeneration needs no code: create a crop asset with a unique Crop ID, configure its price, timing, visual, and effect assets, then add it to the shared catalog. For a new effect type, add a `GardenSessionEffectDefinition` subclass that applies its modifier through `GardenSessionBuffController` and assign it to the crop.