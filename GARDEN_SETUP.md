# Garden Setup

`Garden` is in Build Settings and can run from its otherwise blank scene. It begins as a personal 10 x 10 garden and persists both crop data and unlocked land locally. The runtime supplies practical fallbacks when scene references are omitted, so the Garden remains playable while art and UI are being assembled.

## 1. Configure The Garden Manager

1. Open `Assets/Scenes/Garden.unity`.
2. Create an empty GameObject named `Garden Manager` and add `GardenGameManager`. This is optional: the scene bootstrap creates one when no manager exists.
3. Set `Starting Garden Size` to `10` and `Maximum Garden Size` to `20`.
4. Set `Expansion Size Step` to `2`, `First Expansion Crystal Cost` to `50`, and `Expansion Cost Multiplier` to `1.5` for the default five upgrades: 10, 12, 14, 16, 18, and 20.
5. Assign `Earth Cube Prefab` and `Plowed Ground Cube Prefab` when custom ground is available. Each should be one cell wide and have a collider.
6. Optionally assign `Water Bar Prefab`, `Crop Status Label Prefab`, `Garden Camera`, and `Garden Light`. A water-bar prefab may contain a world-space `Slider`; its value is updated automatically. A crop-status prefab must contain a world-space `TMP_Text` component. Both crop UI prefabs face the player camera automatically.

The manager records the unlocked size and expansion level with the same Garden save as plots, seeds, and harvested crops. An upgrade spends local `Crystals`, increases the next price by the configured multiplier, rebuilds the visible grid, and preserves every saved plot.

## 2. Configure The Local Garden Player

1. Create or select a `Garden Player Prefab`, then add `GardenLocalPlayerController` and `CharacterController` to its root. The controller is available from the Add Component menu under `Garden Local Player Controller`.
2. Optionally assign a `Garden Player Spawn Point` Transform.
3. Create an empty child on the player behind and above the worm, then assign it to `Camera Position Transform` on `GardenLocalPlayerController`. Its initial offset determines the third-person camera distance and starting angle.
4. Assign the worm child Animator to `Worm Animator`, or leave the field empty to find the first child Animator automatically. Its controller must expose the `IsMoving` and `IsDoing` bool parameters. Set `Doing Animation State Name` to the full Animator state path, such as `Base Layer.Bite Attack`. Each successful garden action restarts that state and clears `IsDoing` after one full cycle. `Doing Animation Duration` is only used when the named state cannot be found.
5. Assign the prefab to `Garden Player Prefab` on `Garden Manager`, then tune `Garden Player Move Speed`, `Garden Interaction Distance`, and `Garden Player Boundary Padding` there.

Without a camera-position transform, the controller uses a third-person fallback behind and above the player. Use WASD or the configured Horizontal and Vertical axes to move relative to the camera, and hold the right mouse button to orbit the camera around the player. The camera keeps its initial distance and always looks at the player. `IsMoving` is true while movement input is present; `IsDoing` is briefly true after a successful plow, plant, water, or harvest action. Movement is clamped to unlocked land, and plot actions only work within the configured interaction distance.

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

## 5. Wire Main Menu Crop Loadout

On the object containing `NetworkLauncher`, assign:

1. `Garden Button` to the button that calls `OpenGarden`.
2. The shared `Garden Crop Catalog`.
3. `Crop Loadout Button Container`, preferably with a Vertical Layout Group.
4. Optionally `Crop Loadout Button Prefab` containing a TMP label.
5. `Crop Loadout Status Text`.

`NetworkLauncher` creates one `Use Crop` button per catalog crop. Selecting one spends a harvested vegetable and queues its effect for the next game session. The queue is consumed only when the local player spawns in `MainGame`, so a failed room start does not waste a crop. If the fields are unassigned, a lower-right runtime fallback panel is created. Opening Garden while in a Photon room leaves that room first.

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