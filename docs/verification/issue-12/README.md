# Results for issue #12

Measured on 2026-12-25 for [issue #12](https://github.com/FennexFox/RW_Searchlight/issues/12). A shader now draws the beam on the ground and on pawns. The light is a cone from the lamp's height down to the aim point, in the drawing and in the game's light.

| Item | Value |
| --- | --- |
| Previous DLL | MVID `5963a1d6-3829-4395-9ec4-bdb4fb425330`, SHA-256 `b568c1ea7d27328baf065466764148a075c4f3625799654ecac958ff16180a0a` |
| New DLL | MVID `87e6c6d8-6aa6-46ec-bb01-a26a487d3727`, SHA-256 `e8a34618645daebc3629882d6c11bf6059e21a8436a1a3a9d83a25e3b40c49fa` |
| Game | RimWorld 1.7.5041, Harmony 3.0.5.0 |
| Combat Extended | 17.0, a development build at commit `ecf1f16dc` |

## What changed

[README.md](../../../README.md#beam-and-illumination) has the rules for players, and the [source guide](../../../Source/README.md) the ones for code.

- The light passes above the ground near the lamp, thins out past the aim point and ends at twice the aim distance. Detection still ends at 60 cells.
- A pawn is lit by the share of its height inside the cone. Its picture is lit from the head down, or evenly when it lies down.
- Shadows have soft edges, and a walking pawn's shadow moves smoothly with it.
- Pawns that lie down, sleep, are downed or are suppressed by Combat Extended count as 0.3 of their standing height. A setting, off by default, does the same for Combat Extended's crouching height.
- A roof past a wall shades the ground behind it like a wall.

For very short tower aims, the drawn and calculated cone is slightly narrower than a true circular cone, by about 17% at 10 cells.

![Standing pawns above, downed pawns below](posture.jpg)

### Pawns behind other things

The light on pawns is drawn wherever something lies above a square just below the pawn layers. Trees, doors and smoke could therefore have been lit too. In night captures with and without the light on pawns, they did not change visibly. The game draws pawns above trees and doors, and smoke changed by at most 6 of 255. Other things drawn above pawns were not tested.

![Pawns beside trees, doors and smoke, and mechanoids](cover-and-mechanoids.jpg)

## Checks

These passed on the new DLL: build without warnings, geometry, `package.ps1`, and the following game checks.

| Runner | Cases |
| --- | --- |
| `Run-Lighting.ps1` | Default, `-Gameplay`, `-Lifecycle`, `-PatchFailure`, `-PawnShadows`, `-Heights` |
| `Run-Lighting.ps1 -Case ce` | Default, `-Gameplay`, `-PawnShadows`, `-Heights` |
| `Run-Coordination.ps1` | Default |
| `Run-Scenarios.ps1` | Default, `-AtmosphereOverhaul` |
| `Run-Visual.ps1` | Default, `-CombatExtended`, `-RenderedPerformance`, `-RenderedPerformance -Rotating` |
| `Run-Optics.ps1` | Default |
| `Run-Runtime.ps1` | `vanilla`, `ce`, `ao`, `both` |

The geometry tests compare the drawing with the sampled light. Of 180,000 points in drawn shadows, none broke the rule for allowed differences. Brightness differed by at most 0.223 on the ground and 0.294 on a body.

The mod settings window was opened in the game with and without Combat Extended, in English and Korean. The setting for crouching pawns shows only with Combat Extended, and the texts fit. The test set its value in code, not with a click. Closing the window saved it, and the next start loaded it.

### Changed tests

| Test | Change | Reason |
| --- | --- | --- |
| Geometry | Tests of the old mesh, its gradient and rounded end are replaced by tests of the cone and the shader's shadows | The old drawing is gone |
| Lighting `-Heights` | The lamp aims at each tested cell. The drawing is compared by share of light. A roof past a wall now shades the ground behind it | Light aimed far away passes above near cells. There is no mesh of brightness levels any more. The roof rule changed |
| Visual | Reads the shader's data instead of the mesh. Expects dark ground near the lamp and light up to twice the aim distance | The cone |
| Visual | Clears the ground to 125 cells instead of 68, and removes the map's animals | The beam reaches 120 cells |
| Coordination | Clears the ground to 110 cells instead of 67 | The beam reaches twice as far as the pawn it aims at |
| Coordination | No longer counts obstacle scans | The beam no longer keeps that count |
| Scenarios, wall | A pawn 5 cells from the tower must be dark. The shaded pawn moved one cell | The light is still 3 cells above the ground there. `-Heights` checks the near side of a wall |
| Scenarios, tracking | A pawn at 60 cells must be dark only while the aim is short of 30. Wall, target and lit pawn moved from 6, 9 and 4 cells to 7, 10 and 6 | The light ends at twice the aim distance, and passes above a pawn at 4 cells |
| Package | Shaders are included, and all three shader Defs must exist | New files |

### Failures

| Check | What happened |
| --- | --- |
| `Run-Coordination.ps1`, `Run-Scenarios.ps1`, `Run-Visual.ps1 -CombatExtended` | Failed once each on the new DLL because the tests expected the old light or cleared too little ground. The scenarios failed twice more while they were being corrected. All pass with the changes above, and the DLL did not change |
| `Run-Visual.ps1` | Failed three times in four runs, each time at another check. An animal in the beam probably caused it, but this was not confirmed: the next four runs, with the same test and better messages, passed. The test now removes animals first |
| `Run-Visual.ps1 -RenderedPerformance -Rotating` | Two runs, one of them with the previous build, timed out before any scene was timed. The cause was not found. Both passed when repeated |
| `Run-Lighting.ps1 -Heights` | Orange light, RGB (255, 188, 114), appeared once on an earlier build of this work, behind a rat at 14 cells. Searchlight light is always gray. The hue matches the game's fire and torch light, as in [issue #15](https://github.com/FennexFox/RW_Searchlight/issues/15), but the source was not recorded. The test now records nearby light sources when this happens. It has not come back |

## Performance

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full
```

Values are medians of three paired differences, lamps on minus lamps off, in milliseconds per tick. The limits are 0.10 ms median and 0.20 ms p95 for ten lamps. All five workloads met them, and the run exited 0. The limits do not apply to 50 lamps.

| Workload | 10 lamps, median / p95 | 50 lamps, median / p95 |
| --- | ---: | ---: |
| Static | +0.0175 / +0.0452 | +0.0441 / +0.0471 |
| Rotating | +0.0644 / +0.0803 | +0.2500 / +0.3831 |
| MovingTarget | +0.0577 / +0.0550 | +0.3163 / +0.4564 |
| ToggledDoor | +0.0127 / +0.0075 | +0.0302 / +0.0344 |
| TowerWalls | +0.0607 / +0.1057 | +0.2607 / +0.3857 |

Raw samples: [full run](full-raw.txt). The local temporary folder is replaced with `%TEMP%`.

Shorter runs (`-Counts 0,10`, 300 warmup ticks, 1,800 measured ticks, three repeats) vary more:

| Build | Readings over a limit | Values over a limit |
| --- | ---: | --- |
| Before the last two changes for speed | 2 of 9 | MovingTarget median 0.107, TowerWalls p95 0.212 |
| Postures compared every 8 ticks | 1 of 12 | MovingTarget 0.107 median, 0.266 p95 |
| New DLL: rays in front of every wall are not traced | 0 of 12 | Highest 0.0882 median and 0.1716 p95 |

### Drawing

`Run-Visual.ps1 -RenderedPerformance -Rotating` draws four lamps for 300 frames. Values are CPU time per frame in ms, at normal / superfast speed, in the third round, when everything is compiled. There is no limit for drawing. The user accepted this cost.

| Scene | Previous build, three runs | New DLL, final run |
| --- | ---: | ---: |
| Rotating turrets over cover | 0.12–0.13 / 0.18–0.20 | 0.21 / 0.30 |
| Rotating towers over walls | 0.22–0.32 / 0.33–0.44 | 0.25 / 0.36 |
| 12 walking pawns | 0.01 / 0.04–0.05 | 0.06 / 0.11 |

Turrets took 0.14 to 0.30 ms at normal speed across all runs of the new drawing. They cost more because the beam reaches twice as far, has more lanes and lights pawns. Every scene held the screen's 90 frames per second, so frame times do not show a difference. An earlier version of the shader took about 0.23 ms of graphics time per beam at 2163 x 1350.

Two changes brought the cost down. The engine makes a new texture whenever one changes, so the shadows are now copied into a buffer. Walls are traced only as far as the last obstacle.

## Changes after review

A review of the pull request led to these changes. The results above are for the DLL named at the top. The ones below are for SHA-256 `8fd5e870943595b2ab578f2becbae655ca79cb699a8b48941da62e742bce62f5`.

- A lane holds 24 shadows instead of 12. When roofs fill it, the two closest to each other share an entry, so that a shadow past them still fits. Otherwise the shadow that takes the least light is left out. Before, a full lane could draw light behind roofs where the calculated light was blocked. The new geometry tests fail on the old code.
- Where pawns overlap on screen, each keeps its light off the others. In a night capture, a pawn standing north of a lit one got 0.7 of the light on its body, although it was outside the beam. Now its body gets none. The light is divided by boxes around the pawns, so a strip of about 0.1 cell above the front pawn's head can still get that pawn's light. Only the four nearest pawns are considered.
- A beam whose graphics setup fails is set up again in the next frame. No test causes such a failure.
- The visual test again checks that the beam's mesh has triangles.

Passed again: build, geometry, `package.ps1`, `Run-Lighting.ps1` (default, `-Lifecycle`, `-PatchFailure`, `-Heights`), `Run-Lighting.ps1 -Case ce -Heights`, all four `Run-Visual.ps1` cases above, and `Run-Runtime.ps1` (`vanilla`, `ce`). `-Heights` compares the drawn beam with the calculated light in the game: 120 points in the base game and 127 with Combat Extended, 71 and 75 of them away from soft edges. The remaining checks were not repeated. The review changed only the drawing, not the calculated light, and they do not compare the two.

Drawing took 0.17 / 0.25 ms for turrets, 0.24 / 0.37 ms for towers and 0.05 / 0.06 ms for walking pawns, measured as in the table above. A run just before the last change gave 0.26 / 0.37, 0.30 / 0.43 and 0.06 / 0.08.
