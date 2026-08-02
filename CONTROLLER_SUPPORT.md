# Controller Support

Controller support uses the Unity Input System package already included in the project. No scene wiring is required: the UI cursor is created automatically at runtime.

## Gameplay Controls

| Input | Action |
| --- | --- |
| Left stick | Move the player |
| Arrow keys | Move the player |
| Right stick | Move the camera while no enemy is locked |
| South face button (`A` on Xbox / `Cross` on PlayStation) | Jump |
| North face button (`Y` on Xbox / `Triangle` on PlayStation) | Use water |
| Left trigger | Dig the highlighted ground voxel |
| Right trigger | Fire earth debris; shots aim at a locked enemy when available |
| D-pad left / right | Switch the current lock-on enemy |
| Right-stick press (`R3`) | Toggle enemy lock-on on or off |
| Select / View | Open or close the host-only question control panel |
| Start / Menu | Open or close the pause menu |

## UI Controls

Whenever the game releases the cursor for a menu, question panel, or other UI, the right stick moves the mouse cursor and the south face button activates the UI element below it. This behaves like a left mouse click.

## Garden Controls

| Input | Action |
| --- | --- |
| Right stick | Move the garden cursor |
| Right shoulder + right stick | Orbit the garden camera |
| South face button (`A` / `Cross`) | Activate a garden UI control or select the plot under the cursor |

## Lock-On Behavior

Lock-on is active only while using a controller. The first controller input automatically locks the nearest living enemy within 30 meters, and a cyan bracket reticle identifies the selected enemy. The player and camera rotate toward that enemy. Lock-on changes automatically when the target dies or leaves range. Any keyboard or mouse input clears the controller lock-on; pressing `R3` lets a controller player deliberately disable or restore it.

The reset and resource-grant shortcuts (`R`, `0`, `N`, `M`, and `B`) are development/testing controls and intentionally remain keyboard-only.