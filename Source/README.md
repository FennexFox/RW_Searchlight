# Source guide

Read this before changing code here. The rules for the whole mod are in [AGENTS.md](../AGENTS.md).

## How a beam works

1. Each tick, `Building_Searchlight` updates the lamp's power, target and aim, then passes the new aim to its `BeamField`.
2. `BeamField` works out the pose, blockers, shadows and light samples. Line-of-sight checks also use it, but follow their own rule (see below).
3. `BeamLightingMap` keeps every lamp's samples on a map and finds the brightest value per cell.
4. `LightingIntegration` holds the only copy of those values. Its `GlowGrid` patches add them to the game's light. The glow getter reads them under a lock, and other readers outside the simulation must do the same.
5. When the lamp is drawn, `BeamRenderer` reads the state of `BeamField` and builds, uploads and draws the mesh.

Light is sampled only at pawns the beam reaches. With Combat Extended, the cells around each of those pawns are sampled too, where the beam reaches them. If the `GlowGrid` patches fail, the beam is still drawn but lights nothing.

## Heights and walls

`Building_Searchlight` holds the lamp heights: `TurretLampHeight` (2 cells) and `TowerLampHeight` (6). `BeamShadowGeometry` holds the height of walls and pawns and the shadow length formula. Everything that casts a shadow uses that formula. `AimHeightCells` only sets the tilt speed.

Walls and closed doors are read from the grid along each ray. Pawns and partial cover are collected in a list, `BeamShadowField`. After the aim moves, the list is collected only when a ray or a draw asks for it.

- For a lamp no taller than a wall, a ray ends at the first wall (`BeamGrid.Trace`).
- For a taller lamp, it continues (`BeamGrid.TraceOver`). The ground is dark to the end of the wall's shadow. Roofed cells past a wall stay dark, and mineable buildings such as rock end the light.

Sampled light and the mesh must use the same rule. `Tests/Geometry` compares them.

Line of sight is separate. The turret's detection, alerts and manual targets use `BeamField.Clear` and `ClearRetainedRay`, which walls always block. The tower's only need an unroofed hostile in range. `BeamField.LightReaches` follows the light. Only two things use it: whether a candidate counts as visible when targets are chosen, and the cells shown in the sweep editor.

## Where things are

| Area | Files |
| --- | --- |
| Lamp state, power, aim, saved settings | `Building_Searchlight.cs` |
| Per-map registration and drawing | `SearchlightMap.cs` |
| Target assignment and reservations | `TargetCoordinator.cs` |
| Detection alerts | `DetectionAlerts.cs` |
| Lamp commands and the sweep editor | `SearchlightCoordinationUI.cs`, `SearchlightSweepUI.cs` |
| Beam geometry and grid traversal, without game types | `BeamGrid.cs`, `BeamCells.cs`, `BeamPose.cs`, `BeamLightField.cs`, `BeamShadowGeometry.cs` |
| Shadows from pawns and cover | `BeamShadowField.cs`, and `ShadowCasters.cs` for changes that affect a beam |
| Timing for profiled test builds | `OpticsProfiler.cs` |

`OpticsProfiler.cs` and its call sites compile only with `OPTICS_PROFILER`, so put new call sites inside `#if OPTICS_PROFILER`. `Tests/DiagnosticBuild.ps1` builds the profiled DLL.
