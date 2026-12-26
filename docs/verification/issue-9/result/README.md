# Results for issue #9

Measured on 2026-12-24, after [issue #9](https://github.com/FennexFox/RW_Searchlight/issues/9) separated the beam optics from the renderer. The change is meant to keep behavior the same. The previous build is the one in the [baseline](../baseline/README.md).

| Item | Value |
| --- | --- |
| Previous DLL | MVID `534c38f5-ed38-4501-a65e-c491d7742f21` |
| New DLL | MVID `280a5b0f-3556-4dd2-8b1a-5c5bb55d7a6f`, SHA-256 `cd951f29e9334c0aa5b3bcb951526c0aab788efde7b8fab1fe33f627ce565896` |
| Game | RimWorld 1.7.5041 rev1065 |
| PC | Intel Core Ultra 7 258V, Windows 11 build 26300, on AC power |

## Direct comparison with the previous build

A temporary harness, not kept in the repository, made one save with the previous DLL. Each DLL then loaded that save twice and ran the same 4,200 scripted ticks with the same random seeds. The scene had 12 lamps, 14 pawns, walls, doors and cover. The script changed beam diameter, aim, sweep, power, roofs, walls, doors and targets, moved pawns, and switched to endpoint lighting and back.

| Compared | Result |
| --- | --- |
| Every tick: sampled and published light, ground glow, glow color, aim, power draw, target locks, reservations and pawn positions | Identical, 53,414 lines in each run |
| Every third tick: hash of each beam mesh | Identical, 3,733 distinct meshes |
| Work counters at the end: samples, obstacle scans, mesh builds and ray traces | Identical |
| Save written at the end, 128,821 lines | Only `realPlayTimeInteracting` differs. It also differs between two runs of the previous DLL |

The new DLL loaded the save made by the previous one in both runs. This comparison covers one scene without Combat Extended.

## Checks

All of these passed on the new DLL: build with no warnings, geometry, `package.ps1`, lighting (default, precise, legacy, lifecycle and pawn shadows), coordination and visual in both modes, scenarios with and without `-PreciseLighting`, runtime (vanilla), and a short `-OpticsProfile` performance run on a diagnostic build.

Both visual checks and the default scenario check failed on the first attempt, with timeouts. Windows was in standby at the time. They passed when repeated with the display on.

### Combat Extended

These checks used Combat Extended 17.0, a development build at commit `ecf1f16dc`. Its `CombatExtended.dll` has SHA-256 `613b5d9a4c66b05cab606f0010ba8a1948a7957b9d004fcace049d6ad3362e4a`. Each ran once on the new DLL. A stable CE release for RimWorld 1.7 will need its own check.

| Check | Result |
| --- | --- |
| `Run-Lighting.ps1 -Case ce -Mode precise` | PASS fresh and reload |
| `Run-Lighting.ps1 -Case ce -PawnShadows` | PASS |
| `Run-Optics.ps1` | PASS |
| `Run-Runtime.ps1 -Case ce` | PASS |

Combat Extended together with Atmosphere Overhaul (`Run-Runtime.ps1 -Case both`) was not run.

## Rendered frames

`Run-Visual.ps1 -RenderedPerformance` ran three times on each build. The median frame interval was about 11.1 ms in every scene on both, which is the 90 Hz display limit, so it cannot show small differences. Offscreen and noncurrent maps still cause no draws, mesh builds or uploads.

| Visible scene at superfast speed, 180 frames | Previous build | New build |
| --- | --- | --- |
| Draw stage total, ms | 1.13, 0.64, 0.39 | 0.68, 0.52, 0.48 |
| Mesh builds | 8, 1, 1 | 1, 1, 1 |

## Full performance run

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full
```

The run completed 72 sample windows and three map unloads and exited 0. All four ten-lamp workloads stayed under the limits of 0.10 ms added median and 0.20 ms added p95. Windows recorded no sleep during the run. Retained managed memory after three map unloads was 4.36 MiB.

Values are medians of three paired differences, precise minus endpoint lighting, in milliseconds.

| Workload | 0 lamps, median / p95 | 10 lamps, median / p95 | 50 lamps, median / p95 |
| --- | ---: | ---: | ---: |
| Static | −0.0007 / +0.0045 | +0.0090 / +0.0129 | +0.0389 / +0.0764 |
| Rotating | +0.0004 / −0.0024 | +0.0209 / +0.0883 | +0.0487 / +0.0215 |
| MovingTarget | +0.0000 / +0.0016 | +0.0414 / +0.1400 | +0.2177 / +0.1361 |
| ToggledDoor | −0.0121 / +0.0059 | +0.0078 / +0.0074 | +0.0097 / +0.0002 |

## Repeat with ten lamps

The ten-lamp p95 differences for Rotating and MovingTarget were higher than in the baseline. To check them, the two DLLs ran alternately (old, new, new, old, old, new) with ten lamps and five repeats per run. Values are medians of 15 paired differences.

| Workload | Previous DLL, median / p95 / mean | New DLL, median / p95 / mean |
| --- | ---: | ---: |
| Rotating | +0.0053 / +0.0357 / +0.0287 | +0.0115 / +0.0515 / +0.0285 |
| MovingTarget | +0.0373 / +0.1007 / +0.0419 | +0.0365 / +0.0899 / +0.0392 |

MovingTarget shows no slowdown. For Rotating the mean is the same. The median is 0.006 ms higher, well inside the spread between repeats. A difference of about 0.01 ms per tick cannot be ruled out.

[Raw samples of the full run](full-raw.txt). The local temporary folder is replaced with `%TEMP%`.
