# Results for issue #35

Checked on 2026-12-26 for [issue #35](https://github.com/FennexFox/RW_Searchlight/issues/35). Both searchlights can be rotated, a new light starts aimed the way it faces, and the turret can be uninstalled and reinstalled.

| Item | Value |
| --- | --- |
| DLL | MVID `82399ff5-5d7c-46d4-bafc-5465f8baa1ee`, SHA-256 `18d16459b987d42bf72d6576093495e0c6afa8807f1e04c3e5bf8e094866d029` |
| Game | RimWorld 1.7.5041 with Harmony. Odyssey for the gravship. A Combat Extended 17.0 development build for the CE startup run |

## What was seen in the game

In each picture the rows are the turret, the tower and the game's mortar. The columns face north, east, south and west.

Placement preview:

![Placement previews in four directions, each with a ring behind the light](preview.jpg)

Blueprints:

![Blueprints in four directions](blueprints.jpg)

Finished buildings, selected:

![Finished buildings in four directions](buildings.jpg)

Two minified searchlight turrets beside the game's mini-turret:

![Minified turrets](minified.jpg)

- The buildings stay upright and only the lamp turns.
- The ring marks the operator's cell. It is the game's own mark, at the same place relative to the building as on the mortar. Pawns cannot operate the lights yet.
- When the tower faces south, the ring is drawn over its mast, because the cell behind it is north of the base.
- The previews were drawn with the call the game makes for the building under the cursor, at fixed cells. No mouse was used.

## Choices

The user chose the turned lamp without an arrow for the preview, a mark on the operator's cell like the mortar's, and a minified turret whose head faces north. The user also decided that aim turns with a gravship.

Like the mortar, a searchlight cannot be placed where its operator's cell is already another building's. Both use the game's `PlaceWorker_PreventInteractionSpotOverlap`.

## Checks

All of these passed.

| Command | Result |
| --- | --- |
| `build.ps1`, `package.ps1` | No warnings. The package check now needs a blueprint picture for each direction |
| `GeometryTests` | Passed |
| `Run-Scenarios.ps1` | Tracking, standby, power and saves as before |
| `Run-Scenarios.ps1 -Placement` | The cases below |
| `Run-Coordination.ps1` | Sharing, reservations and alerts as before |
| `Run-Lighting.ps1`, and with `-Lifecycle` | Light added, removed and loaded as before |
| `Run-Visual.ps1` | Passed |
| `Run-Runtime.ps1 -Case vanilla` and `-Case ce` | Passed |

`-Placement` covers:

- Both buildings in four rotations: first aim, picture, blueprint picture, the operator's cell, and that the game refuses a blocked one.
- No shared operator's cell: each light beside a light, a blueprint of its own kind and a mortar, and a mortar beside each light. The game refuses it with its own message, and accepts the same building one cell farther away.
- A turret minified while it lights and tracks a hostile. No light, lock, reservation or chosen target stays. It is installed facing east with its settings kept, tracks again, and is reinstalled facing north.
- A save with a minified turret and a tower that is still turning. Loading keeps the tower's aim, and the turret is then installed facing west.
- A gravship landing turned by 0, 90 and 180 degrees. Fixed, patrol and current aim turn with the ship.

The rule about shared cells was added after the other harnesses had run. It changes only the Defs, so the DLL is the same. `build.ps1`, `package.ps1`, `-Placement` and both `Run-Runtime.ps1` cases were run again with it.

## Not checked

- The gravship was moved with the game's launch and landing calls. The flight on the world map and the landing cutscene were not played.
- A save made during a flight was not loaded. The fixture clears the mark that such a save loses, then lands the ship.
- Blueprints were completed directly. No pawn uninstalled, carried or installed the turret.
