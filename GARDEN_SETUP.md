# Garden Setup

The project now includes `Garden` in Build Settings. Opening it from the Main Menu creates a playable 50 by 50 garden even when no scene objects, UI, or prefabs have been assigned.

## 1. Create a configurable Garden Manager

1. Open `Assets/Scenes/Garden.unity`.
2. Create an empty GameObject named `Garden Manager`.
3. Add the `GardenGameManager` component.
4. Leave the Grid Width and Grid Depth at `50` for the requested 50 by 50 platform.
5. Assign `Earth Cube Prefab` and `Plowed Ground Cube Prefab` if you have them. Use one-unit prefabs with colliders. The manager instantiates the plowed prefab only after a plot is plowed.
6. Optionally assign a Camera, Directional Light, and a world-space water-bar prefab. A water-bar prefab can contain a `Slider`; its value is updated automatically.

When an object is not assigned, the manager creates a practical fallback: brown cube ground, darker plowed ground, colored capsule crops, blue world-space water bars, a camera, a light, and a UI panel. A manually placed `GardenGameManager` prevents the runtime bootstrap from creating a second manager.

## 2. Configure Crop Data

1. Create a catalog with `Assets > Create > Digging Deeper > Garden > Crop Catalog`.
2. Create crop assets with `Assets > Create > Digging Deeper > Garden > Crop`.
3. Create reusable effect assets from `Assets > Create > Digging Deeper > Garden > Effects`.
4. Add the crop assets to the catalog's `Crops` list.
5. Assign the same catalog to both `GardenGameManager` and `NetworkLauncher`.

Configure the three starter crops as follows:

| Crop | Crop ID | Growth Duration Hours | Session Effect |
| --- | --- | ---: | --- |
| Carrot | `carrot` | `5` | Movement Speed effect, multiplier `1.2` |
| Corn | `corn` | `12` | Dig Range effect, multiplier `1.5` |
| Lettuce | `lettuce` | `1` | Health Regeneration effect, percent `0.01`, interval `10` |

Seed prices are data on each crop asset. The runtime fallback uses 10 diamonds for carrots, 25 for corn, and 15 for lettuce; adjust these in the crop assets as desired. Assign each crop's `Plant Prefab` to use a custom visual. If it is empty, the crop gets a colored primitive placeholder.

Without a catalog, the same carrot, corn, and lettuce definitions are created in memory automatically, including their requested timings and effects.

## 3. Wire Garden UI Manually

Create a Canvas in the Garden scene and assign the following `GardenGameManager` fields:

1. `Plow Button`, `Water Button`, `Harvest Button`, and `Return Button`.
2. `Resources Text` and `Status Text` using TextMeshProUGUI.
3. `Shop Button Container` and `Seed Button Container`, typically empty RectTransforms with a Vertical Layout Group.
4. Optionally assign a button prefab with a TMP label to `Shop Button Prefab` and `Seed Button Prefab`.

The manager adds button listeners itself, so no Inspector `On Click` entries are required. Shop buttons buy seeds with diamonds. Seed buttons select a seed and switch the interaction mode to Plant. The player then clicks ground cubes in this order: plow an earth cube, plant a selected seed on it, and water the crop with one potion. Harvest is available when the remaining timer reaches zero.

If any of the required UI fields are missing, the manager creates a complete fallback control panel at runtime. It includes Plow, Water, Harvest, Return, Shop, Seed, status, and resource controls.

## 4. Wire Main Menu UI Manually

On the object containing `NetworkLauncher`, assign:

1. `Garden Button` to the separate menu button that should call `OpenGarden`.
2. The shared `Garden Crop Catalog`.
3. `Crop Loadout Button Container`, preferably with a Vertical Layout Group.
4. Optionally `Crop Loadout Button Prefab`, containing a TMP label.
5. `Crop Loadout Status Text`.

`NetworkLauncher` binds the button and dynamically creates one `Use Crop` button for each catalog entry. Selecting one spends one harvested vegetable immediately and queues its effect for the next game session. One crop from each crop ID can be queued. The queued crops are consumed when the local player actually spawns in `MainGame`, so a failed room start does not waste them.

If these fields are unassigned, `NetworkLauncher` creates a separate lower-right Garden panel at runtime. Opening Garden while in a Photon room leaves that room first, preventing a personal garden visit from synchronizing all room players to the new scene.

## 5. Timing And Effects

- A potion sets a crop's water level to 100%.
- Water falls by 10 percentage points per real 24-hour day. The saved UTC timestamp is advanced when the Garden opens, regains focus, or is running, so time away from the game counts.
- A crop's growth timer advances only while its water is above 0%. If it dries out while the game is closed, only the portion of elapsed time before it ran dry counts toward growth.
- Carrot increases the local player's movement speed by 20% for the session.
- Corn increases the local player's voxel targeting/digging range by 50% for the session.
- Lettuce restores 1 HP every 10 seconds while health is below the normal maximum of 100. This implements the intended "slow HP recover" behavior; the request's literal "HP is less than 0" condition would never occur in the existing health system.

## 6. Add More Crops

Adding another vegetable using speed, dig-range, or regeneration effects requires no code: create a crop asset, give it a unique Crop ID, configure price/growth/prefab, assign one or more reusable effect assets, and add it to the shared catalog. For a genuinely new gameplay effect, add a new `GardenSessionEffectDefinition` subclass that applies its modifier through `GardenSessionBuffController`, then assign that effect asset to crops as usual.