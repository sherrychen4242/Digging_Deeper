# Earth Debris And Enemy Setup

## What Was Added

- Every destroyed earth cube creates an earth-debris pickup worth 10 debris by default.
- Earth debris is a session-only player resource. It starts at 0, is cleared when a world session starts or ends, and is never saved in `LocalPlayerProgress`.
- Right mouse button fires earth debris from the center of the local player's camera. A shot costs 5 debris, has a configurable cooldown, and deals 20 damage by default.
- Enemies use a runtime NavMesh built from the earth-cube colliders. They route across valid cube surfaces instead of moving directly through terrain.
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
5. In `Enemy Definition > Navigation`, configure the body dimensions and movement:
   - `Movement Speed`: movement speed used by the NavMesh agent.
   - `Agent Radius` and `Agent Height`: match the enemy's actual body. The radius must fit through intended cube-surface routes.
   - `Agent Base Offset`: raise or lower the agent until its feet sit on the cube surface.
   - `Agent Acceleration` and `Agent Angular Speed`: tune how quickly the enemy starts and turns.
6. Do not add a `NavMeshAgent` to the prefab. The world creates one on the runtime enemy wrapper and configures it from `EnemyDefinition`.
7. If the imported model already has a `NavMeshAgent`, remove it from the prefab. The runtime system also disables child agents defensively.
8. Disable `Apply Root Motion` on the model's Animator. NavMesh movement owns the enemy's world position.

The runtime system disables prefab colliders because the voxel NavMesh owns terrain navigation and projectile hits use the configured `Projectile Hit Radius`. Keep colliders only if the visual needs them for an unrelated local effect; they will not be used for movement collisions.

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

## 7. Configure Runtime NavMesh Navigation

No static NavMesh bake is required for the generated voxel terrain.

1. Ensure the earth-cube prefab has an enabled, non-trigger collider. The generated fallback cubes already have `BoxCollider` components.
2. On `ProceduralVoxelWorld`, leave `Enemy Nav Mesh Agent Type Id` at `0` unless the project uses a custom Navigation agent type.
3. If you use a custom type, set this value to that agent type ID. The runtime surface and every runtime enemy agent use the same value.
4. Leave `Nav Mesh Rebuild Delay` around `0.2` seconds. It batches rapid earth-cube destruction into fewer builds.
5. Leave `Nav Mesh Sample Distance` around `4` initially. Increase it only when an enemy can spawn near a valid surface but cannot find it.

The authoritative master client builds the navigation data from the current earth-cube colliders after generation and after terrain changes. Enemies only move after a valid NavMesh position and destination are found. They do not fall back to direct transform movement, which prevents terrain cutting.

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
5. Destroy a cube that reveals an enemy. Confirm that the enemy reaches the cube surface, routes around terrain where a route exists, and does not pass through remaining cubes.
6. Move a second player near that enemy. Confirm the enemy continues following and attacking only the player who destroyed the cube that revealed it.
7. Fire one earth-debris projectile that does not deplete the spider's health. Confirm that the health bar decreases and the `Hit` animation plays for every connected player.
8. Fire enough additional projectiles to deplete the spider's health bar. Confirm that its health bar disappears, the `Death` animation plays, its body remains for two seconds, and then it is destroyed. Confirm that the successful shooter receives a monster-destroyed match statistic immediately.
9. Collect the magic orb or otherwise finish the match. Start another session and verify that Earth Debris starts at 0.

## Troubleshooting

- Enemy does not move: confirm the earth cubes have enabled colliders, wait for the short runtime NavMesh rebuild, and verify that `Enemy Nav Mesh Agent Type Id` is correct.
- Enemy appears in a hole and stays still: increase `Nav Mesh Sample Distance` slightly, or make sure there is a reachable exposed cube surface nearby.
- Enemy walks but does not animate: verify the Animator is assigned or nested beneath the prefab and that `IsRunning` and `Attack` parameters match the strings in `EnemyDefinition` exactly.
- Spider does not react when hit: add the `Hit` trigger, an `Any State -> Hit` transition, and a `Hit -> Running` exit transition. Verify that `Hit Trigger Parameter` in `EnemyDefinition` is exactly `Hit`.
- Spider disappears without a death animation: add the `Death` trigger and an `Any State -> Death` transition, then verify that `Death Trigger Parameter` in `EnemyDefinition` matches exactly. Keep `Death Body Destroy Delay` at `2`.
- Enemy health bar is misplaced: assign a head-level `HealthBarAnchor` and set its local offset to zero.
- Projectiles do not fire: collect at least 5 earth debris, make sure the cursor is locked to the game view, and verify the right mouse button is not over UI.
- Projectile does not damage an enemy behind terrain: this is intentional. The master checks earth-cube collisions before applying a projectile hit.

## Multiplayer Authority Notes

The master client validates voxel destruction, debris collection, firing cooldowns, debris spending, projectile impacts, enemy health, and enemy attacks. Other clients receive synchronized reward, projectile, and enemy state events. This keeps damage and inventory authoritative while preserving the existing Photon architecture.