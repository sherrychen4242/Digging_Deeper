# Earth Debris And Enemy Setup

## What Was Added

- Every destroyed earth cube creates an earth-debris pickup worth 10 debris by default.
- Earth debris is a session-only player resource. It starts at 0, is cleared when a world session starts or ends, and is never saved in `LocalPlayerProgress`.
- Right mouse button fires earth debris from the center of the local player's camera. A shot costs 5 debris, has a configurable cooldown, and deals 20 damage by default.
- Spiders use an exposed-voxel-face graph rather than a floor-only NavMesh. They can crawl across every exposed top, side, underside, edge, and step of the earth-cube terrain without passing through remaining cubes.
- When a player's standing cube is within a spider's configured range and a clear arc exists, the spider can jump to that cube. Each spider has its own jump cooldown and trajectory settings.
- An enemy is locked to the player who revealed its cube. It does not retarget other players.
- Each enemy prefab gets its own HP, damage, attack cooldown, movement, collision radius, health-bar anchor, and Animator settings through `EnemyDefinition`.
- Every nonlethal earth-debris hit plays a synchronized hit animation on the enemy.
- A dead spider triggers its death animation, stops participating in gameplay immediately, and its body is destroyed two seconds later by default.

## 1. Let Unity Compile The New Script

1. Open the project in Unity and wait until the import/compile spinner finishes.
2. Confirm that `EnemyDefinition` appears in the Add Component search.
3. If Unity reports an existing script compilation error, resolve that error before configuring prefabs. The new gameplay scripts cannot run while any project script fails to compile.

## 2. Create Or Configure An Enemy Prefab

Repeat these steps for every enemy type, such as a small enemy, a heavy enemy, or a fast enemy.

1. Create or open the enemy prefab in Prefab Mode.
2. Keep the animated model and its `Animator` component inside the prefab. The model can be the prefab root or a child.
3. Add `EnemyDefinition` to the prefab root. Adding it to a child also works, but the root is easier to maintain.
4. In `Enemy Definition > Combat`, configure:
   - `Maximum Health`: total HP for this enemy.
   - `Attack Damage`: damage dealt to its discovering player per attack.
   - `Attack Cooldown`: seconds between attacks.
   - `Attack Distance`: how close the enemy must be before it attacks.
   - `Projectile Hit Radius`: the forgiving hit radius used by earth-debris projectiles.
5. In `Enemy Definition > Navigation`, set `Movement Speed`. It is the crawl speed used across all exposed cube faces.
6. In `Enemy Definition > Surface Traversal`, configure:
   - `Surface Offset`: the distance between the spider root and the cube face. Start at `0.2`; increase it only when a large visual model visibly intersects the terrain.
   - `Surface Path Replan Interval`: how often a spider recalculates its route toward the moving player. Keep the default `0.25` seconds unless the target moves unusually fast.
   - `Surface Rotation Speed`: how promptly the spider rotates its up-axis to match walls, ceilings, and cube edges.
   - `Surface Snap Distance`: the largest distance at which a spider is considered attached to a cube face and may begin a jump. Keep the default `1.25` for one-unit earth cubes.
7. In `Enemy Definition > Jump`, configure:
   - `Jump Cooldown`: seconds between successful jumps. Default: `2`.
   - `Maximum Jump Horizontal Distance`: the farthest platform-to-platform horizontal jump. Default: `4.5`.
   - `Maximum Jump Vertical Distance`: maximum difference in landing height. Default: `2.5`.
   - `Jump Duration` and `Jump Arc Height`: control the jump speed and arc. Defaults: `0.55` and `1.25`.
   - `Jump Clearance Radius`: the earth-collider clearance used to reject a blocked arc. Default: `0.12`.
8. Do not add a `NavMeshAgent`, `NavMeshSurface`, or Rigidbody movement controller to a spider prefab. The world owns movement on a runtime wrapper.
9. Disable `Apply Root Motion` on the model's Animator. Surface traversal owns the spider's world position and rotation.

The runtime system disables spider-prefab colliders because the exposed-face graph owns traversal and projectile hits use the configured `Projectile Hit Radius`. Keep colliders only if the visual needs them for an unrelated local effect; they are not used for spider movement.

### Suggested Starting Profiles

| Enemy | Maximum Health | Attack Damage | Attack Cooldown | Movement Speed |
| --- | ---: | ---: | ---: | ---: |
| Small | 40 | 5 | 0.8 | 3.5 |
| Standard | 100 | 10 | 1.0 | 2.0 |
| Heavy | 220 | 20 | 1.5 | 1.2 |

With the default 20 projectile damage, the small, standard, and heavy profiles take 2, 5, and 11 hits respectively.

## 3. Configure The Enemy Animator

Each enemy has a running animation by default, plays a hit reaction for nonlethal earth-debris damage, uses an attack animation when it reaches attack range, and plays a death animation when its HP reaches zero.

1. Create an Animator Controller for the enemy if it does not already have one.
2. Add a looping `Running` state and make it the default state.
3. Add an `Attack` state using the attack clip.
4. Add a non-looping `Hit` state using the spider's hit-reaction clip.
5. Add a non-looping `Death` state using the death clip.
6. Add these Animator parameters with the exact spelling and capitalization:
   - Bool: `IsRunning`
   - Trigger: `Attack`
   - Trigger: `Hit`
   - Trigger: `Death`
7. Add a transition from `Running` to `Attack` with the `Attack` trigger condition. Usually disable `Has Exit Time` for this transition so attacks begin promptly.
8. Add a transition from `Attack` back to `Running`. Enable `Has Exit Time` so the attack animation can finish.
9. Add a transition from `Any State` to `Hit` with the `Hit` trigger condition. Disable `Has Exit Time` so the reaction starts immediately, then add a `Hit -> Running` transition with `Has Exit Time` enabled.
10. Add a transition from `Any State` to `Death` with the `Death` trigger condition. Disable `Has Exit Time` for this transition so the spider visibly dies as soon as its HP reaches zero.
11. Do not add a transition out of the `Death` state. The runtime body is removed after the configured delay instead.
12. Assign the Animator in `Enemy Definition > Animation > Animator`. It is optional when the Animator is under the same prefab because the script can find it automatically.
13. Leave `Running Bool Parameter`, `Attack Trigger Parameter`, `Hit Trigger Parameter`, and `Death Trigger Parameter` as `IsRunning`, `Attack`, `Hit`, and `Death`, or change each field and its matching Animator parameter together.
14. Leave `Death Body Destroy Delay` at `2` for the required two-second corpse lifetime. This value is synchronized to every client when the enemy dies.

`IsRunning` is set true when the enemy is moving toward its discovering player. It is set false while the enemy is attacking or cannot currently reach its target. The attack trigger is sent only when an actual attack is applied by the master client. The hit trigger is sent by the master client on each nonlethal earth-debris impact and is synchronized to every client. When a spider dies, it stops navigating, attacking, accepting projectile hits, and showing its health bar immediately; then the `Death` trigger is sent and its visual body is removed after two seconds.

## 4. Set The Enemy Health-Bar Position

The health bar is created automatically at runtime. No health-bar prefab is required.

1. In the enemy prefab, create an empty child named `HealthBarAnchor` near the top of the model's head.
2. Drag that child into `Enemy Definition > Health Bar > Health Bar Anchor`.
3. Set `Health Bar Local Offset` to `(0, 0, 0)` when the anchor is already at the desired height.
4. Otherwise, leave the anchor empty and tune the default offset, such as `(0, 2.2, 0)`.
5. Enter Play Mode and adjust the anchor or offset until the bar is visibly above the model.

The bar is camera-facing and its fill is synchronized with enemy HP.

## 5. Assign Enemy And Debris Prefabs To The World

1. Open `Assets/Scenes/MainGame.unity`.
2. Select the GameObject with `ProceduralVoxelWorld`.
3. In `Prefabs & Effects`:
   - Set `Enemy Prefabs` size to the number of enemy types you created.
   - Drag each configured enemy prefab into an element.
   - Drag the visual earth-debris prefab into `Earth Debris Prefab`.
4. `Monster Prefab` remains a compatibility fallback. It is used only when `Enemy Prefabs` is empty or an element is missing. Populate `Enemy Prefabs` for the new per-enemy configuration workflow.
5. The world chooses a populated enemy-prefab slot deterministically from the destroyed cube ID. All clients therefore create the same enemy type without a random desynchronization.

### Earth-Debris Prefab Requirements

1. Use a visual-only prefab, such as a small earth chunk, a mesh, a particle effect, or a rotating object.
2. Do not add `WorldRewardPickup`, `EarthDebrisProjectile`, Photon components, or pickup logic to the prefab. The world creates those runtime controllers.
3. A collider is optional. The runtime system disables it for pickup and projectile visuals.
4. Make the prefab visually readable at a small scale because it is both the dropped pickup and the projectile visual.

## 6. Tune Earth Debris

On `ProceduralVoxelWorld`, use the `Earth Debris` section:

- `Earth Debris Per Destroyed Voxel`: defaults to 10.
- `Earth Debris Cost Per Shot`: defaults to 5.
- `Earth Debris Damage`: defaults to 20.
- `Earth Debris Shot Cooldown`: defaults to 0.35 seconds.
- `Earth Debris Projectile Speed`: defaults to 20 world units per second.
- `Earth Debris Projectile Lifetime`: defaults to 3 seconds.
- `Maximum Earth Debris Shot Origin Distance`: server-side validation distance for the firing camera origin. Keep this slightly larger than the distance from the player root to the camera, normally 2 to 3.

Each earth-debris drop uses the existing pickup magnet behavior. The player who destroyed a normal cube can collect its debris; existing public-reward behavior is preserved for the master-client unlimited-resource mode.

## 7. Configure Spider Surface Navigation

No static NavMesh bake is used or required for the generated voxel terrain.

1. Ensure the earth-cube prefab has an enabled, non-trigger collider. The generated fallback cubes already have `BoxCollider` components.
2. On `ProceduralVoxelWorld`, leave `Surface Graph Rebuild Delay` around `0.2` seconds. It batches rapid cube destruction into one topology rebuild.
3. The authoritative master builds a graph containing every exposed face of every remaining earth cube. Faces are linked only through shared cube edges, so a spider can move from a top to a wall, across a wall, around a corner, onto another platform, or across an underside without using a direct path through terrain.
4. When any earth cube is destroyed, active spider paths are invalidated immediately. Spiders pause briefly while the graph rebuilds, then route against the new terrain shape.
5. A jump is considered only when the target player is standing on an earth-cube face. The master validates jump distance, height difference, cooldown, and a sampled clearance arc against earth colliders before moving the spider.

## 8. Optional HUD Assignment

`PlayerHud` now has an optional `Earth Debris Text` field.

1. Add a TMP text object to the gameplay HUD if you want a custom placement.
2. Assign it to `Player Hud > Earth Debris Text`.
3. Leave the field empty to let the script create a copy below the existing Water text at runtime. This automatic fallback needs `Water Text` assigned.

The displayed value updates when debris is collected or spent.

## 9. Controls And Functional Test

1. Start a room and destroy an earth cube with the left mouse button.
2. Verify that one earth-debris pickup appears, magnetizes toward the eligible player, and grants 10 debris on collection.
3. Aim with the center of the camera and press the right mouse button to fire.
4. Verify that each shot costs 5 debris and cannot fire faster than the configured cooldown.
5. Destroy a cube that reveals a spider. Confirm that it attaches to an exposed earth-cube face, moves around cube edges, climbs a vertical side, and reaches another top surface without passing through any remaining cube.
6. Stand on a nearby but separate earth-cube platform within the spider's `Maximum Jump Horizontal Distance`. Confirm that the spider jumps only when its arc is clear, lands on the cube under the player, and does not jump again until `Jump Cooldown` elapses.
7. Stand behind an earth-cube wall or place a cube in the jump arc. Confirm that the spider does not use a blocked jump and instead uses the exposed-face route when one exists.
8. Move a second player near that spider. Confirm the spider continues following and attacking only the player who destroyed the cube that revealed it.
9. Fire one earth-debris projectile that does not deplete the spider's health. Confirm that the health bar decreases and the `Hit` animation plays for every connected player.
10. Fire enough additional projectiles to deplete the spider's health bar. Confirm that its health bar disappears, the `Death` animation plays, its body remains for two seconds, and then it is destroyed. Confirm that the successful shooter receives a monster-destroyed match statistic immediately.
11. Collect the magic orb or otherwise finish the match. Start another session and verify that Earth Debris starts at 0.

## 10. Configure The Main Player Worm Animator

1. Open `Assets/Resources/NetworkPlayer.prefab`. The root keeps `NetworkPlayerController`, `PlayerStats`, and its `PhotonView`; `VoxelInteractor` is added automatically at runtime. Do not add a `PhotonAnimatorView` because the controller synchronizes its Animator flags through RPCs.
2. Keep the animated worm as a child and assign `Worm_Controller` to its Animator. `NetworkPlayerController` finds that child Animator automatically, though its `Worm Animator` field can be assigned explicitly.
3. Use these exact Bool parameters: `IsMoving`, `IsDigging`, `IsDead`, `IsAttacking`, and `IsHit`. Keep the Float parameters `DiggingAnimationSpeed`, `AttackingAnimationSpeed`, and `HitAnimationSpeed`; `NetworkPlayerController` sets them so one-shot clips fit their gameplay windows.
4. Use the following ordered Override layers. The worm clips animate the full rig, so an active higher layer deliberately owns the visible pose while lower state machines continue evaluating without interrupting it:
   - `Locomotion`: `Idle` is the default, with `Idle -> Move Forward In Place` when `IsMoving` is true and the reverse transition when it is false.
   - `Action`: `Empty` is the default, with `Empty -> Bite Attack` on `IsDigging` and `Empty -> Projectile Attack` on `IsAttacking`. Each action returns to `Empty` when its Bool is false. Bind `DiggingAnimationSpeed` to Bite Attack's Speed Multiplier and `AttackingAnimationSpeed` to Projectile Attack's Speed Multiplier.
   - `Hit Reaction`: `Empty` is the default, with `Empty -> Take Damage` on `IsHit`, then back to `Empty` when false. Bind `HitAnimationSpeed` to Take Damage's Speed Multiplier. It is above `Action`, so a hit reaction takes visual priority without making either state machine oscillate.
   - `Death`: `Empty` is the default, with `Empty -> Die` on `IsDead`, then back to `Empty` at respawn. It must be the final, highest layer.
5. Do not use `Any State` transitions in these four state machines. For every listed transition, disable `Has Exit Time`, set `Transition Duration` to `0`, and disable `Can Transition To Self`.
6. Enable `Loop Time` only for `Idle` and `Move Forward In Place`. Disable it for `Bite Attack`, `Projectile Attack`, `Take Damage`, and `Die`.
7. Keep `Apply Root Motion` disabled because the network player controller owns world movement. The controller derives action durations from the imported clips. The current death clip imports as `Take 001`; if a replacement clip cannot be found automatically, set `Death Animation Duration` on `NetworkPlayerController` to that clip's full duration.
8. On `NetworkPlayerController`, set `Camera Focus Height Offset` to move only the local camera upward. Assign `Earth Debris Launch Point` to the animated `RigMouth` transform, or to a custom child transform positioned at the center of the mouth. Debris begins at that point and is directed toward the center-screen raycast target.

Successful left-click voxel destruction sets `IsDigging` for its serialized `Digging Animation Duration`; accepted right-click debris shots set `IsAttacking` for the authoritative `Earth Debris Shot Cooldown`; nonlethal monster damage sets `IsHit` for its serialized `Hit Animation Duration`. Every accepted action restarts its state at the beginning, including rapid consecutive actions. Lethal damage and falls set `IsDead`, clear the other flags, play only the highest `Death` layer, then respawn. These events are synchronized to all connected clients.

## Troubleshooting

- Spider does not move after a cube is destroyed: confirm the earth cubes have enabled colliders and wait for the short `Surface Graph Rebuild Delay`. The spider resumes when the master has rebuilt the exposed-face graph.
- Spider does not climb a wall cleanly: increase that prefab's `Surface Offset` in small steps, such as from `0.2` to `0.3`. Do not compensate with a larger jump clearance radius unless the visual body is genuinely larger.
- Spider never jumps: confirm the player is standing on an earth cube, reduce the horizontal or vertical gap, and ensure the direct arc is not blocked. Then review `Maximum Jump Horizontal Distance`, `Maximum Jump Vertical Distance`, and `Jump Cooldown` on that spider prefab.
- Spider jumps through a visual obstacle: increase only that prefab's `Jump Clearance Radius` gradually, for example from `0.12` to `0.2`.
- Enemy walks but does not animate: verify the Animator is assigned or nested beneath the prefab and that `IsRunning` and `Attack` parameters match the strings in `EnemyDefinition` exactly.
- Spider does not react when hit: add the `Hit` trigger, an `Any State -> Hit` transition, and a `Hit -> Running` exit transition. Verify that `Hit Trigger Parameter` in `EnemyDefinition` is exactly `Hit`.
- Spider disappears without a death animation: add the `Death` trigger and an `Any State -> Death` transition, then verify that `Death Trigger Parameter` in `EnemyDefinition` matches exactly. Keep `Death Body Destroy Delay` at `2`.
- Enemy health bar is misplaced: assign a head-level `HealthBarAnchor` and set its local offset to zero.
- Projectiles do not fire: collect at least 5 earth debris, make sure the cursor is locked to the game view, and verify the right mouse button is not over UI.
- Projectile does not damage an enemy behind terrain: this is intentional. The master checks earth-cube collisions before applying a projectile hit.

## Multiplayer Authority Notes

The master client validates voxel destruction, debris collection, firing cooldowns, debris spending, projectile impacts, enemy health, and enemy attacks. Other clients receive synchronized reward, projectile, and enemy state events. This keeps damage and inventory authoritative while preserving the existing Photon architecture.