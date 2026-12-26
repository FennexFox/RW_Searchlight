# Source guide

Read this before changing code here. The rules for the whole mod are in [AGENTS.md](../AGENTS.md).

## How a beam works

1. Each tick, `Building_Searchlight` updates the lamp's power, target and aim, then passes the new aim to its `BeamField`.
2. `BeamField` works out the pose, blockers, shadows and light samples. Line-of-sight checks also use it, but follow their own rule (see below).
3. `BeamLightingMap` keeps every lamp's samples on a map and finds the brightest value per cell.
4. `LightingIntegration` holds the only copy of those values. Its `GlowGrid` patches add them to the game's light. The glow getter reads them under a lock, and other readers outside the simulation must do the same.
5. When the lamp is drawn, `BeamRenderer` reads the state of `BeamField`, uploads the outline of the beam and its shadows, and draws them with the shader in `Shaders`.

Light is sampled only at pawns the beam reaches. With Combat Extended, the cells around each of those pawns are sampled too, where the beam reaches them. If the `GlowGrid` patches fail, the beam is still drawn but lights nothing.

## The cone

`BeamPose` splits the beam, seen from above, into straight lanes from the lens. The lane is the sideways part of the angle from the cone's axis, and the lamp's height adds the vertical part. `ConeShare` combines them as a share of the cone's half angle: up to 1 is lit.

- `LitPart` is the share of a thing's height that is inside the cone.
- `Falloff` thins the light out past the aim point and ends it at twice the aim distance (`FadeTo`).
- `BeamLightField.IntensityAt` turns these into the game's light. Cells around a pawn use that pawn's height.

`Landing` in `Shaders/DS_BeamLight.glsl` repeats the cone for the drawn ground, and `Tests/BeamShadeReader.cs` repeats the shader for tests. Change them together.

## Suppression with Combat Extended

`Patches/CombatExtended.xml` adds `StatPart_LitBySearchlight` to Combat Extended's `Suppressability` stat. Combat Extended reads that stat for each shot near a pawn and multiplies the suppression by it. The patch looks for the stat, so without Combat Extended nothing is added and nothing runs. The mod needs no reference to Combat Extended's DLL.

The part multiplies the stat according to the contrast that `LightingIntegration.AddedGlow` returns: the game's `GroundGlowAt` with searchlights minus the same call without them. For the second call, a flag for the current thread makes the `GlowGrid` patch leave the value alone. Code that sets this flag must put back the value it found, in a `finally` block or a finalizer, because the uses can nest. The game therefore works out both values, and there is no copy of its formula to keep in step. A cell without searchlight light returns early.

The part can run wherever the stat is read, for example for the info card, for gear or for a pawn off the map. It keeps no state, so there is nothing to save or clean up. If the `GlowGrid` patches fail, there is no contrast and the stat stays as it is.

## Walking speed

The game's `StatPart_Glow` slows humanlike pawns in the dark, and a beam would take that away. `LitMoveSpeed` patches that part. While it works out `MoveSpeed` for a hostile on a lit cell, the same flag hides searchlights from the glow grid, so the pawn walks as fast as without them. The part also serves work speeds, which are left alone. If one of its two methods cannot be patched, neither stays patched, so the speed and its explanation agree.

This matters most with Combat Extended. The game sets the cost of a step when a pawn enters a cell. Without Combat Extended only the pawn's own cell is lit, so the new cell is usually still dark at that moment. With it the cells around the pawn are lit too.

## Heights and walls

`Building_Searchlight` holds the lamp heights: `TurretLampHeight` (2 cells) and `TowerLampHeight` (6). `BeamShadowGeometry` holds the height of walls and of standing pawns and the shadow length formula. `PawnStature` lowers pawns that lie down or, with the setting on, crouch in Combat Extended. `ShadowCasters` watches for the change, because a pawn can lie down without moving. Everything that casts a shadow uses that formula. `AimHeightCells` only sets the tilt speed.

Walls and closed doors are read from the grid along each ray. Pawns and partial cover are collected in a list, `BeamShadowField`. After the aim moves, the list is collected only when a ray or a draw asks for it.

- For a lamp no taller than a wall, a ray ends at the first wall (`BeamGrid.Trace`).
- For a taller lamp, it continues (`BeamGrid.TraceOver`). The ground is dark to the end of the wall's shadow. Roofed cells past a wall stay dark and shade the ground behind them like a wall, and mineable buildings such as rock end the light.

Sampled light and the drawn beam must use the same rule. `Tests/Geometry` compares them.

## Drawing

The tower's lamp is drawn north of its cell (`DrawnHeadOffset`), because the picture shows height that way. This moves only the light in the air. The lit ground and everything calculated still start at the cell. The mesh is one outline around both parts, and it is drawn twice:

1. Below pawns: the lit ground, and the light in the air where it is low.
2. Above the tower: the light in the air where it is higher than people and walls (`AboveFrom` and `AboveTo` in `Shaders/DS_Beam.frag.glsl`). Without this pass, the beam looks cut where it crosses a wall on screen.

The map mesh holds the tower's mast. `Building_SearchlightTower.DrawHead` draws the part above the cell again over pawns, then the head and, while the lamp is on, the bright lens. `SearchlightTowerBaseLights` marks the base in the dark while the tower has power, also on standby. It is only a picture and adds no light to the map. Its two bright spots lie on the amber plates of `SearchlightTower`, so remake it when those move. The head turns to the beam's direction on screen, which differs from `AimHeading`. The tower's pictures are square because the build menu gives an icon the proportions of `drawSize`. The icons and blueprint pictures of both lights show the base and head together, so remake them when either part's art changes. The blueprint has a picture for each direction, which also shows the control box, and the placement preview uses it too. A minified turret has its own picture without the box (`Building_Searchlight.Graphic`), because the game would draw only the base.

The buildings rotate, but their pictures must not. `drawRotated` off keeps them upright, and `allowFlip` off keeps the game from mirroring them when they face west.

The control box is a separate picture (`SearchlightTurretControls`, `SearchlightTowerControls`), two cells wide and centered on the light. `Building_Searchlight.Print` puts it in the map mesh, so it costs nothing per frame. The picture is named for the way the building faces, with the box on the opposite side. West mirrors east. For a light that faces south the box is behind the light, so it is drawn below the light.

`BeamShade` stores, for each lane, the depths where something shades the beam. `BeamRenderer` copies that into a buffer, because the engine makes a new texture for every change to one, and the shader softens every edge in one place. A pawn's shadow is drawn from where the pawn is drawn, while light is sampled by cell.

A lamp releases its mesh, materials and buffer when it despawns, when its map is removed and when the game disposes the map. The last one is all that happens when the player loads a save or leaves for the main menu: the game then calls `SearchlightMap.Dispose` and not `MapRemoved`.

The lit ground lies below pawns and does not light them. `PawnLight` lights each pawn's picture by the part of its height in the cone, from the head down, or evenly when it lies down. It takes two draws per pawn:

1. `DS_PawnMark` draws a square just below the layers pawns are drawn in. Where something hides the square, it sets stencil bit 32.
2. `DS_PawnLight` lights only the marked pixels. A mark does not say whose pixel it is, so the shader also gets the boxes of up to four pawns close by. The pawn in front lights its whole box, and one behind lights what is left of its own.

The mark does not tell a pawn from other things drawn above that square. Trees, doors and smoke are not visibly lit. Two overlapping beams add up in the picture, while sampled light uses the maximum.

Drawn shadows and sampled light may differ only:

- within the soft edge on either side of the sampled edge, whose middle lies on the sampled edge for things standing still
- in the caster's own cell, where the drawn shadow starts below the middle of the thing
- at the rounded end corners, on the outer 30% of the shadow's width
- for a pawn between two cells

`Tests/Geometry/DrawnShadeTests.cs` checks this rule.

`DetectionMark` draws the mark over a detected pawn the way the game draws its own overlays, with the `MetaOverlay` shader above light and darkness. Its tip stays just above the pawn's picture. People have a fixed height. Animals and mechanoids fill very different parts of their pictures, so `Measure` reads each texture's outline once, when a mark first needs it.

Line of sight is separate. The turret's detection, alerts and manual targets use `BeamField.Clear` and `ClearRetainedRay`, which walls always block. The tower's only need an unroofed hostile in range. `BeamField.LightReaches` follows the light. Only two things use it: whether a candidate counts as visible when targets are chosen, and the cells shown in the sweep editor.

## Rotation and moving

`aimHeading`, `fixedHeading` and `patrolHeading` are compass directions while a light is on a map. Off the map they are relative to the way the building faces, so `SpawnSetup` adds the building's rotation. `DeSpawn` sets them to 0, which points a new or reinstalled light the way it faces. For a gravship it subtracts the old rotation instead, so the aim turns with the ship. `TurnAim` does both, so a new heading must be added there. This needs no extra saved state. The game does not save its own mark for things on a gravship, so do not test `BeingTransportedOnGravship` when spawning.

The game also ticks a minified building, so `Tick` returns early when the light is not on a map.

## The operator

`CompSearchlightOperator` uses the game's `CompMannable` and `ManTurret` job. `Needed` is true until Gun Turrets is finished. In `Building_Searchlight`, `CanTrack` adds the operator to `CanScan`. Detecting, keeping a target and turning in Sweep and Automatic ask for `CanTrack`, or for `IsOperated` where power is already known. `CanScan` and `IsOperating` do not ask for an operator, because a fixed light works unattended and a lit light stays lit.

- The class must stay a subclass of `CompMannable`. Hostile pawns look for turrets to man by that exact type, and the game casts what they find to `Building_TurretGun`, which would throw an error.
- The game does not save who mans a building, so the comp saves it and marks the pawn as manning when it loads. Otherwise a loaded light would release its target before the pawn's first tick.
- The job never ends by itself. After the research, `CompTick` ends it for a pawn at the light, and for a pawn that was still on its way when it arrives.
- `CompProperties_SearchlightOperator` adds the line in the research window when the Defs load. A patch would need a translation by position in the list, which could replace another mod's line.

## Choosing targets

`TargetCoordinator` counts the lights that have reserved each pawn. Every light scans once in 30 ticks and takes the best candidate: visible ones first, then by the policy's rank of that count, then the nearest, then the lowest pawn ID. Independent ignores the count, Spread prefers the lowest and Concentrate the highest.

A light with a valid lock looks for a better target only under Spread, while it shares its target, and under Concentrate, while some target has more lights than its own. `MayFindBetterTarget` decides this from the counts, so lights in the largest group, or in groups of equal size, cost no candidate list. Both policies move only to a visible target, after 120 ticks on the lock and the same alternative in two consecutive scans.

Sleeping and dormant hostiles are left out (`IsAwake`), as in the game's own rule for active threats. They do not count as detected, so they cause no alerts and do not wake a light on standby. A manual target is kept while it sleeps. Its lock does not change when it wakes, so `TargetCoordinator` remembers such lights and reports the acquisition then. Unlike the game's rule, insects that defend their hive and prisoners who break out still count.

A hostile in panicked flight (`IsFleeing`) ranks below every other one, before visibility and policy. A light on one looks for another hostile at every scan and moves at once. Moves for Spread and Concentrate never go from another hostile to a fleeing one, so a light cannot switch back and forth. A fleeing hostile that is alone still wakes a light on standby and raises an alert.

The two cannot chase each other. Concentrate needs strictly more lights on the new target than on the present one, so a target with one light gains no more by moves. Spread moves only from a shared target to a free one, and is then alone there. Keep both conditions strict when changing them.

## Where things are

| Area | Files |
| --- | --- |
| Lamp state, power, aim, saved settings | `Building_Searchlight.cs` |
| Per-map registration and drawing | `SearchlightMap.cs` |
| The operator until Gun Turrets is researched | `CompSearchlightOperator.cs` |
| Target assignment and reservations | `TargetCoordinator.cs` |
| Detection alerts, and the mark over a detected pawn | `DetectionAlerts.cs`, `DetectionMark.cs` |
| Lamp commands and the sweep editor | `SearchlightCoordinationUI.cs`, `SearchlightSweepUI.cs` |
| Beam geometry and grid traversal, without game types | `BeamGrid.cs`, `BeamCells.cs`, `BeamPose.cs`, `BeamLightField.cs`, `BeamShadowGeometry.cs` |
| How tall a pawn is now | `PawnStature.cs` |
| Shadows from pawns and cover | `BeamShadowField.cs`, and `ShadowCasters.cs` for changes that affect a beam |
| The beam of one lamp, light on a map, and the `GlowGrid` patches | `BeamField.cs`, `BeamLightingMap.cs`, `LightingIntegration.cs` |
| Suppression with Combat Extended | `StatPart_LitBySearchlight.cs`, `../Patches/CombatExtended.xml` |
| Walking speed of lit hostiles | `LitMoveSpeed.cs` |
| Mod settings | `SearchlightSettings.cs` |
| Drawing | `BeamRenderer.cs`, `BeamShade.cs`, `PawnLight.cs`, `../Shaders`, `../Defs/Shaders_Searchlight.xml` |
| Timing for profiled test builds | `OpticsProfiler.cs` |

`OpticsProfiler.cs` and its call sites compile only with `OPTICS_PROFILER`, so put new call sites inside `#if OPTICS_PROFILER`. `Tests/DiagnosticBuild.ps1` builds the profiled DLL.
