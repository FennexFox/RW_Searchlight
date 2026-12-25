# Results for issue #13

Measured on 2026-12-25 for [issue #13](https://github.com/FennexFox/RW_Searchlight/issues/13). The tower is drawn tall, and its visible beam starts at the raised lamp. The calculated light did not change, and the lamp height stays at 6 cells.

| Item | Value |
| --- | --- |
| DLL | MVID `465aaa70-69e3-406f-9f00-6664b7160878`, SHA-256 `05e51f1d03c40a7ff11f9acf66de6d131bf8a6dd020c8282a4a04a523bd6739f` |
| Game | RimWorld 1.7.5041 |
| Combat Extended | 17.0 development build |

## What was seen in the game

![Beams over walls to the west and east, a beam to the south, a beam over a long wall, and the tower among pawns and walls by day](tower.jpg)

- Pawns and walls north of the tower are behind it, and a pawn south of it is in front. Of two towers in a column, the southern one is in front.
- The lens is bright while the lamp is on and dull while it is off.
- The beam continues over walls. With a wall 3 to 4 cells from a lamp aimed 10 cells away, east and west, the light in the air covers 5 to 6% of the picture along the middle of the beam before, on and just behind the wall.
- The selection brackets are on the base cell. The blueprint and the build preview show the whole tower. The frame shows only its cell.
- The head and beam stay visible when the base is just below the screen.

`Run-Visual.ps1` on the same DLL also captured a [fixed beam](fixed-beam.jpg), a [beam clipped by a wall](partial-wall.jpg) and [three turrets sharing targets](target-sharing.jpg). The mod's README shows them.

## Lamp height

Heights of 4, 5 and 6 cells were compared in night captures. The user kept 6. A lower lamp shortens the dark ground in front of the tower by only one or two cells, but lengthens the dark strip behind a wall.

Calculated for the default beam diameter, in cells:

| Lamp height | Ground lit, aim 10 | Ground lit, aim 30 | Strip behind a wall at 10 | Strip behind a wall at 20 |
| --- | --- | --- | ---: | ---: |
| 4 | 6 to 20 | 20 to 60 | 10 | 20 |
| 5 | 6 to 18 | 21 to 51 | 7 | 14 |
| 6 | 7 to 17 | 22 to 46 | 5 | 10 |

## Checks

These passed on this DLL: build without warnings, geometry, `package.ps1`, and the following game checks.

| Runner | Cases |
| --- | --- |
| `Run-Lighting.ps1` | Default, `-Heights`, `-Lifecycle`, `-PatchFailure` |
| `Run-Lighting.ps1 -Case ce` | `-Heights` |
| `Run-Visual.ps1` | Default, `-CombatExtended`, `-RenderedPerformance`, `-RenderedPerformance -Rotating` |
| `Run-Coordination.ps1`, `Run-Scenarios.ps1` | Default |
| `Run-Runtime.ps1` | `vanilla`, `ce` |

The full performance run and `Run-Optics.ps1` were not repeated, because the calculated light did not change. `package.ps1` now also checks the icon, the blueprint and the tower's separately drawn parts.

## Drawing cost

CPU time per frame in ms for four lamps at normal / superfast speed, third round, measured as for [issue #12](../issue-12/README.md#drawing).

| Scene | Issue #12, last two runs | This DLL, one run |
| --- | ---: | ---: |
| Rotating towers over walls | 0.24 / 0.37 and 0.30 / 0.43 | 0.30 / 0.45 |
| Rotating turrets over cover | 0.17 / 0.25 and 0.26 / 0.37 | 0.23 / 0.35 |
| 12 walking pawns | 0.05 / 0.06 and 0.06 / 0.08 | 0.05 / 0.07 |

The turret's drawing code path did not change, so its difference shows how much runs vary. The tower's cost is at the upper end of the earlier runs. Graphics time was not measured. A tower's beam is now drawn in two passes.
