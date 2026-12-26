# Results for pull request #55

Checked on 2026-12-26 for [pull request #55](https://github.com/FennexFox/RW_Searchlight/pull/55). Beams release their graphics buffers when the player loads a save, and code without effect is gone from the beam geometry.

| Item | Value |
| --- | --- |
| DLL | MVID `919d3a81-ef12-4ffb-bddf-354204357078`, SHA-256 `c784d3c683a11ceaeb872fdf8abce616ed2ec18bb89f77f07fb94f350832da19` |
| Build before the change | SHA-256 `1176123dc453c963d0996123e3661b1442959de9e64e45cee8936389f94d0bca` |
| Game | RimWorld 1.7.5041 with Harmony 3.0.5.0 |

## Checks

| Command | Result |
| --- | --- |
| `build.ps1`, `package.ps1`, geometry tests | No errors. The package was verified |
| `Run-Runtime.ps1` | Passed. With the build before, the new check found the buffers of all ten drawn beams still held after loading a save |
| `Run-Scenarios.ps1`, also with `-Operator` | Passed |
| `Run-Lighting.ps1`, also with `-Gameplay`, `-PawnShadows`, `-Heights` and `-Lifecycle` | Passed |
| `Run-Visual.ps1`, `Run-Optics.ps1 -Check Walk` | Passed |
| `Run-Coordination.ps1` | Failed once at "unoccupied door closes", then passed three times |
| `Run-Optics.ps1 -Check Suppression` | Failed once at "a pawn off the map has the plain value", then passed three times |
| `Run-Scenarios.ps1 -Placement`, `Run-Lighting.ps1 -PatchFailure` and `-Case ce` | Passed |
| `Run-Runtime.ps1` with `-Case ce`, `ao` and `both` | Passed |
| `Run-Optics.ps1`, and `-Check Walk -WithoutCombatExtended` | Passed |

The cause of the two failures is not known. Up to three games were running at once when they happened, and two during the repeats.

Not tested: leaving for the main menu.

## Performance

`Run-LightingPerformance.ps1 -Full` ran alone and exited 0 after three map unloads. All five workloads with ten lamps met the limits of 0.10 ms median and 0.20 ms p95. Values are what the lamps add per tick, in ms. The limits do not apply to 50 lamps.

| Workload | 10 lamps, median / p95 | 50 lamps, median / p95 |
| --- | ---: | ---: |
| Static | +0.0141 / -0.0249 | +0.0424 / -0.0367 |
| Rotating | +0.0558 / +0.0283 | +0.2106 / +0.2761 |
| MovingTarget | +0.0628 / +0.0634 | +0.2799 / +0.3202 |
| ToggledDoor | +0.0055 / -0.0346 | +0.0205 / +0.0048 |
| TowerWalls | +0.0684 / +0.1390 | +0.2636 / +0.3103 |
