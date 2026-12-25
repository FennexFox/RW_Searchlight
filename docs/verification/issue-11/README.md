# Results for issue #11

Measured on 2026-12-24 and 2026-12-25 for [issue #11](https://github.com/FennexFox/RW_Searchlight/issues/11). Shadows now end where the height of the lamp and the object put their end, and the tower's light passes over walls.

| Item | Value |
| --- | --- |
| Previous DLL | MVID `a7acc85b-fb75-4d41-98dc-6654be09bd8e`, SHA-256 `0d68d528c4b5f822b830af7d254a9cfde6a73c861f3bbe76253ec0579ce7951a` |
| New DLL | MVID `5963a1d6-3829-4395-9ec4-bdb4fb425330`, SHA-256 `b568c1ea7d27328baf065466764148a075c4f3625799654ecac958ff16180a0a` |
| Game | RimWorld 1.7.5041 rev1065, Harmony 3.0.5.0 |
| Combat Extended | 17.0, a development build at commit `ecf1f16dc` |
| PC | Intel Core Ultra 7 258V, Windows 11 build 26300, on AC power |

## Rules

The turret's lamp counts as 2 cells high and the tower's as 6. [README.md](../../../README.md#beam-and-illumination) has the length formula and the heights of objects.

![Night captures of shadows from a person, a chunk and an elephant](shadow-lengths.jpg)

![Night captures of the tower's light over walls, a room and rock](tower-walls.jpg)

### Pawn height

The height of a pawn is the square root of its body size. Combat Extended gives a human 1 cell and measures the sprites of animals and mechanoids. Its height was read in game for 134 races ([data](ce-heights.tsv)). A fitted power of body size had an exponent of 0.48.

| Rule | Mean difference from CE, in cells |
| --- | ---: |
| Square root of body size | 0.21 |
| Cube root | 0.24 |
| Body size | 0.48 |

| Pawn | Body size | Height here | Height in CE |
| --- | ---: | ---: | ---: |
| Rat | 0.2 | 0.45 | 0.31 |
| Hare | 0.2 | 0.45 | 0.54 |
| Human | 1 | 1.00 | 1.00 |
| Muffalo | 2.4 | 1.55 | 1.64 |
| Elephant | 4 | 2.00 | 1.84 |
| Thrumbo | 4 | 2.00 | 3.15 |

An elephant is as tall as the turret's lamp, so it shades to the end of the turret's beam. Posture is ignored: a downed pawn keeps its height, although CE lowers it.

### Walls

Walls, closed doors and other buildings that block sight count as 2 cells high. Buildings the game marks as mineable end the tower's light. These are natural rock, ore, smoothed rock and collapsed rock.

A roof past a wall darkens only the cells below it. If a roofed room has an open door on its far side, light can therefore resume right behind that door.

## Tower cost

The tower went from 200 W, 75 steel and 1 component to 250 W, 100 steel and 2 components, because its light now passes over walls. [These values are provisional](../power-balance.md). They changed after the measurements below, which do not depend on them. The scenario, runtime and package checks were repeated with them.

## What follows the light

| Use | Change |
| --- | --- |
| Turret detection, manual targets, alerts and keeping a lock | None. Walls block them as before |
| Tower detection, manual targets, alerts and keeping a lock | None. They need an unroofed hostile in range, behind a wall or not |
| Tower preference for visible targets | A hostile past the dark strip now counts as visible. The tower can choose it over a nearer one it cannot light, and Spread can move a tower to it |
| Sweep editor preview | For the tower, shows cells past the dark strip and leaves out the strip |

## Light in game

`Run-Lighting.ps1 -Heights` checks 22 scenes with a pawn just inside and just outside each shadow's end. The published light, the game's ground light and the drawn mesh agreed at every point. The scenes include a perimeter wall, a roofed room, two walls, a door that opens and closes, rock, and walls that touch only at their corners.

The geometry tests compare random scenes with a separate implementation of the rule. None of 15,924 sampled points and 38,595 drawn points differed. Where the ends of two shadows cross, a thin sliver can be drawn with the wrong brightness: 3 of 567,978 points in random scenes with several objects. The light on pawns is not affected. None of 53,136 turret rays and 371,952 tower points leaked between walls that touch at their corners.

### Combat Extended

Lower is better for the shooter. CE averages the light around a target, so values change gradually across an edge.

| Scene | Distance | CE lighting penalty | With nothing in the way |
| --- | ---: | ---: | ---: |
| Tower, wall at 20 | 30, in the strip | 1.000 | 0.715 |
| | 31, past it | 0.790 | 0.698 |
| Tower, person at 30 | 36, in the shadow | 0.692 | 0.641 |
| | 37, past it | 0.655 | 0.633 |
| Turret, person at 10 | 20, in the shadow | 0.864 | 0.813 |
| | 21, past it | 0.836 | 0.813 |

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

Four existing tests changed because the rules changed:

| Test | Change | Reason |
| --- | --- | --- |
| Lighting `-PawnShadows` | Chunk and pawn moved from 20 to 30 cells | A chunk's shadow from 20 no longer reaches the receiver at 40 |
| Scenarios, wall and door | The tower must leave a pawn in the strip dark and light one past it | The tower's light passes over walls |
| Scenarios, tracking | The hidden target moved from 14 to 9 cells | At 14 it is past the strip, so the tower would see it |
| Coordination, visibility | The hidden pawn moved into the strip. A new step moves it past the strip and expects the tower to count it as visible | Same |

One check failed once. `Run-Lighting.ps1 -Case ce -PawnShadows` found orange light, RGB (255, 187, 114), where gray light of 23 was expected. Searchlight light is always gray. The hue matches the game's fire and torch light, as in [issue #15](https://github.com/FennexFox/RW_Searchlight/issues/15), but the source was not found. Three repeats passed.

## Performance

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full
```

Values are medians of three paired differences, lamps on minus lamps off, in milliseconds per tick. The limits are 0.10 ms median and 0.20 ms p95 for ten lamps. All five workloads met them, and the run exited 0.

| Workload | 10 lamps, median / p95 | 50 lamps, median / p95 |
| --- | ---: | ---: |
| Static | +0.0055 / +0.0129 | +0.0240 / +0.0514 |
| Rotating | +0.0337 / +0.0364 | +0.1275 / +0.2155 |
| MovingTarget | +0.0377 / +0.0988 | +0.2026 / +0.3201 |
| ToggledDoor | +0.0077 / +0.0054 | +0.0200 / +0.0208 |
| TowerWalls (new) | +0.0804 / +0.1198 | +0.3363 / +0.4621 |

TowerWalls first exceeded the median limit, at 0.1135 ms. Two changes brought it down:

- A turning lamp now collects the pawns and cover in its beam only when a sampled ray or a draw needs them. This also halved Rotating, which was at 0.076 ms in issue #10. For a visible lamp, that work moves from the tick to the frame.
- Rays read the map's own grid directly and stop once the answer is settled.

Two full runs on the new DLL came before this one. Rotating was 0.0323 and 0.0206 ms there, and the other three older workloads stayed within 0.042 ms median and 0.115 ms p95. Both runs passed, but their TowerWalls values were not usable: ticks with the lamps off varied from 0.13 to 0.43 ms between repeats, and one run reported the lamps as faster than no lamps. The scene now holds ambient pawns in both conditions, as MovingTarget does, and lamps-off ticks stayed between 0.068 and 0.074 ms.

After this run, the harness was changed to never place a lamp under a roof, where a tower cannot run. A TowerWalls run with ten lamps and three repeats then gave 0.0756 ms median and 0.0930 ms p95.

Retained managed memory after three map unloads was 4.5 MiB. Raw samples: [full run](full-raw.txt). The local temporary folder is replaced with `%TEMP%`.

### Rendered frames

`Run-Visual.ps1 -RenderedPerformance -Rotating` turns four lamps for 300 frames, so meshes are built all the time. Each build ran twice. Values are the averages of the two runs.

| Scene and speed | Previous, frame median | New, frame median | Previous, build and upload per mesh | New, build and upload per mesh |
| --- | ---: | ---: | ---: | ---: |
| Turrets over cover, normal | 6.16 ms | 5.75 ms | 0.080 ms | 0.090 ms |
| Turrets over cover, superfast | 5.43 ms | 4.98 ms | 0.031 ms | 0.039 ms |
| Towers over cover and walls, normal | 6.80 ms | 6.19 ms | 0.050 ms | 0.080 ms |
| Towers over cover and walls, superfast | 5.78 ms | 5.17 ms | 0.051 ms | 0.080 ms |

The p95 frame time was 45 to 46 ms for both builds. Meshes take longer because shadows have ends and the tower's light continues past walls, which the previous build did not draw. A static lamp builds no meshes.
