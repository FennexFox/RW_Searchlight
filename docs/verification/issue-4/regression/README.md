# Issue #4 1.7 functional regression

Run date: 2026-12-04. Tests use the installed RimWorld 1.7.5028 rev893 game and the checkout's 1.7 assembly. Each runner verified assembly MVID `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e`. Harmony was 3.0.4.0. This final check covers 1.7 only; no 1.6 or Combat Extended run is included.

## Completed fixtures

| Fixture | Result | Evidence |
|---|---|---|
| Precise lighting | PASS fresh and reload | [runner output](1.7-precise-lighting.txt) |
| Pawn shadows | PASS fresh | [runner output](1.7-pawn-shadows.txt) |
| Target coordination | PASS fresh and current save/load | [runner output](1.7-coordination.txt) |
| Gameplay scenarios | PASS fresh and current save/load | [runner output](1.7-scenarios.txt) |
| Lighting lifecycle | PASS fresh and reload | [runner output](1.7-lifecycle.txt) |
| Precise rendered visuals | PASS | [runner output](1.7-visual.txt) |
| Rendered performance | PASS on 1.7.5026 | [frame timings and build counts](../frames/candidate-169a161-1.7.txt) |

The precise-lighting fixture confirmed `GroundGlowAt(ignoreSky: true)` was 0.5 at the endpoint and 0.0 at the midpoint, and restored precise mode after reload. The pawn-shadow fixture covered pawn size and cover attenuation, stacked and coincident pawns, carried and dropped blockers, opaque-wall clipping, overlapping lights, and mode restoration. Coordination covered target sharing and redistribution, manual locks, reservations, alerts, map isolation and removal, plus save/load of precise lighting and coordination state. The gameplay scenarios covered fixed/sweep/automatic operation, 60/61-cell range, wall and door behavior, target roofs, tower roof shutdown, tracking and rotation limits, power loss, sweep boundaries, and night-only standby across save/load. The lifecycle runner passed fresh and reload; it recorded three map-unload cycles and successful retry after hook cleanup failure. The 1.7.5028 rendered-visual fixture saved captures at 18 and 60 cells, at the rounded tip, with partial and full walls, in an empty lane, and with a pawn shadow. The 18-cell beam ended visually at cell 20; the 60-cell beam's cap reached cell 62; a full wall stopped it at cell 29.5. With a pawn in the lane, the pawn cell measured 0.5000 ground glow and the downstream shadow cell 0.3247. The separate 1.7.5026 rendered-performance run matched the game build used by the existing eager reference: 180-frame medians were about 4.166 ms, and offscreen/noncurrent scenes had zero candidate mesh builds and uploads. See the [rendered frame comparison notes](../frames/README.md#current-candidate-169a161-on-17) for the historical eager-reference qualification.

Representative rendered frames:

![18-cell rendered beam](frames/1.7-18-cells.png)

![Partial-wall clipping](frames/1.7-partial-wall.png)

![Pawn shadow and ground illumination](frames/1.7-pawn-shadow.png)

## Environment and commands

| Game | Version | Assembly MVID | Mods |
|---|---|---|---|
| Installed RimWorld | 1.7.5028 rev893 | `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e` | Harmony 3.0.4.0; Directed Searchlights checkout |
| Isolated frame-test mirror | 1.7.5026 rev1164 | `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e` | Harmony 3.0.4.0; Directed Searchlights checkout |

Commands run from the mod root:

```powershell
.\Tests\Lighting\Run-Lighting.ps1 -Mode precise -RimWorldPath 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
.\Tests\Lighting\Run-Lighting.ps1 -PawnShadows -RimWorldPath 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
.\Tests\Coordination\Run-Coordination.ps1 -PreciseLighting -RimWorldPath 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
.\Tests\Scenarios\Run-Scenarios.ps1 -RimWorldPath 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
.\Tests\Lighting\Run-Lighting.ps1 -Lifecycle -RimWorldPath 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
.\Tests\Visual\Run-Visual.ps1 -PreciseLighting -RimWorldPath 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
.\Tests\Visual\Run-Visual.ps1 -RenderedPerformance -RimWorldPath 'C:\Temp\RW_Searchlight_issue4_baselines\RimWorld-1.7.5026-isolated'
```

Per-fixture runner outputs are preserved beside this report. The runner produced all 14 required visual captures; four representative rendered frames are preserved here.
