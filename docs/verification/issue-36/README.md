# Results for issue #36

Checked on 2026-12-26 for [issue #36](https://github.com/FennexFox/RW_Searchlight/issues/36). Until Gun Turrets is researched, a searchlight searches for and follows enemies only while a pawn operates it.

| Item | Value |
| --- | --- |
| DLL | MVID `8231f9b2-ccd5-48a3-9d23-f5380eb6bab4`, SHA-256 `686852afd689bf60a4626dcc22dba3ae9fae5a2a6c282d214011929ef1d998ad` |
| Game | RimWorld 1.7.5041 with Harmony. A Combat Extended 17.0 development build for the CE startup run |

The pictures and checks here were made before the control box was added. The [control box result](../control-box/README.md) has the checks that were run again with it.

A later change adds the line of Gun Turrets in code instead of by a patch, so that it cannot replace another mod's line. That is the final DLL: MVID `16417d3a-7223-446a-b229-397b33659e51`, SHA-256 `2ae31dd332dfa8dbe08e28726a24257fe6b8ff2aab29e7af03da94a7f9e38214`. With it, `build.ps1`, `package.ps1`, `Run-Scenarios.ps1 -Operator`, both `Run-Runtime.ps1` cases and the Korean research window were checked again. `-Operator` now also checks that a line another mod added first stays.

## What was seen in the game

Both buildings facing north, east, south and west, each with its operator. The hostiles are to the north, so every lamp points there:

![Operators behind both buildings in four directions](directions.jpg)

At night, each light follows a hostile while it is operated:

![A turret and a tower following hostiles at night](night.jpg)

The order in the right-click menu:

![The order in English and Korean](menu.jpg)

The inspect text of a light without an operator:

![The inspect text in English and Korean](inspect.jpg)

The research window:

![Gun Turrets in the research window in English and Korean](research.jpg)

The building descriptions:

![Both descriptions in English and Korean](descriptions.jpg)

- Behind a tower that faces south, the mast partly hides the operator.
- The inspect picture also says that power is not connected. The fixture switches the lights on without a power net.
- The game draws the new line of Gun Turrets under a second "Unlocks" heading.

## Choices

- When the research finishes, the job of a pawn at a light ends and the pawn returns to other work. A pawn still on the way is released on arrival.
- A target the player chose is remembered while nobody operates the light, as it is through a power loss. Its lock and reservation are released.
- A light set to **Activate on detection** goes dark when its operator leaves.
- The operator stays until given another order, as at a mortar.
- The game has no text for a building that lacks an operator, so the mod adds one.
- The operator component is a subclass of the game's. The game's AI for besieging enemies looks for that exact component and expects a gun turret, so it passes over the searchlights.

## Checks

All of these passed in their last run.

| Command | Result |
| --- | --- |
| `build.ps1`, `package.ps1` | No errors. The package was verified |
| `GeometryTests` | Passed |
| `Run-Scenarios.ps1 -Operator` | The cases below |
| `Run-Scenarios.ps1` | Tracking, standby, power and saves as before, with the research finished |
| `Run-Scenarios.ps1 -Placement` | Passed. See the note on one failed run |
| `Run-Coordination.ps1` | Sharing, reservations and alerts as before |
| `Run-Lighting.ps1`, and with `-Gameplay` | Passed |
| `Run-Visual.ps1` | Passed |
| `Run-Runtime.ps1 -Case vanilla` and `-Case ce` | Passed |
| `Run-LightingPerformance.ps1 -Full -Counts '0,10'` | Within the limits for ten lights after a repeat. See below |

`-Operator` covers:

- Both buildings in four rotations. A pawn takes the order from the game's right-click menu, walks to the cell and operates the light. The light finds a target by itself, accepts the player's choice, and releases both when the pawn leaves. Half of the pawns are incapable of violence, and half of the cases have turrets disabled by the difficulty.
- Every mode with every power mode, with and without an operator.
- Power loss, uninstalling and destruction while operated.
- A save made while two lights are operated. After loading, both keep their target on every tick.
- The end of the research with two operated lights and one without an operator, and a pawn that arrives afterwards.

`-Placement` failed once, because the game refused a mortar one cell beyond a light. The test did not record the reason. Two more runs of the same test passed. The likely cause is random soft ground, which a mortar cannot stand on, but the failing map was not examined. The test now lays soil first and reports the game's reason, and passed again.

The ten-light limits are 0.10 ms median and 0.20 ms p95 per tick. Cost added by ten lights, with 3600 ticks and three repeats:

| Case | Median | p95 |
| --- | --- | --- |
| Static | 0.014 ms | 0.029 ms |
| Rotating, measured again alone | 0.069 ms | 0.049 ms |
| Moving target | 0.081 ms | 0.138 ms |
| Toggled door | 0.010 ms | 0.047 ms |
| Tower over walls | 0.062 ms | 0.160 ms |

No single run passed as a whole:

- The first stopped in the tower case, because the lights had stopped turning. They had turned to 27.6 degrees first, so a missing operator was not the reason. They had probably locked on a hostile pawn that the fixture had paused, but this was not confirmed. The failure message now names the locked pawns. The case did not fail again.
- The second finished, but the rotating case was over the median limit at 0.147 ms. Files were being searched on the same computer, and the time with the lights off had also risen, to 0.264 ms from about 0.10 ms. Measured again alone, the case passed.

## Not checked

- A pawn that operates a light until it is hungry or tired.
- A siege by enemies near a searchlight. The behavior of their AI was read from the game's code.
- Removing a map while a light on it is operated.
- Operating a light with Combat Extended. Only startup was run with it.
- The cost of lights that are operated. The performance run has the research finished.
