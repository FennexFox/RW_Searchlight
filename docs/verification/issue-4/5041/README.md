# RimWorld 1.7.5041 release qualification

Measured on 2026-12-24 with RimWorld 1.7.5041 rev1065 and the packaged 1.7 DLL from `3a5c6ca`, MVID `2a4ac36a-186d-427c-9542-ee7979f21963`. This is the DLL that passed the Combat Extended checks on 1.7.5028.

## Full performance run

The fixture completed 72 windows and three map unloads and ended with `PASS;`. The runner exited 0 under the [millisecond limits](../5028/README.md): less than 0.10 ms added median and 0.20 ms added p95 for ten lamps.

| Workload | 10 lamps, median / p95 ms | 50 lamps, median / p95 ms |
| --- | ---: | ---: |
| Static | +0.0055 / −0.0015 | +0.0328 / +0.0513 |
| Rotating | +0.0055 / +0.0047 | +0.0191 / −0.0604 |
| MovingTarget | +0.0390 / +0.0896 | +0.2241 / +0.1348 |
| ToggledDoor | −0.0014 / −0.0360 | +0.0092 / −0.0179 |

Values are medians of three paired differences against endpoint lighting. Fifty lamps are a stress test outside the gate. Under the earlier percentage limits the ten-lamp MovingTarget result would have failed (+63.31% / +38.00%). With zero lamps the p95 difference reached +0.076 ms, which indicates the noise in that column. Retained managed memory after three map unloads was 4.35 MiB. The Combat Extended archive (27 MB) was downloaded and hashed while this run was in progress.

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full -Seed SearchlightPerf
```

[Raw samples](full-raw.txt)

## Combat Extended

The official [development snapshot](https://combatextended.lp-programming.com/CombatExtended-latest.zip) was downloaded on 2026-12-24. It is a development build: the latest stable GitHub release, 16.7.4.0, targets 1.6. The archive is 26,801,841 bytes with SHA-256 `cc8446c295b67581b660b3da85bd47cda08e73cf195540ba62df73f445331923`. The game log reported `Combat Extended 17.0 (1aa7fe0710-dev)`. It was linked into the game's Mods folder only while the checks ran.

| Check | Result |
| --- | --- |
| `Run-Lighting.ps1 -Case ce -Mode precise` | [PASS fresh and reload](ce-precise.txt) |
| `Run-Optics.ps1` | [PASS](ce-optics.txt) |
| `Run-Lighting.ps1 -Case ce -PawnShadows` | [Run 1 failed](ce-shadows-1.txt), [run 2 passed](ce-shadows-2.txt), [run 3 passed](ce-shadows-3.txt) |

In the failed shadow run the blocking pawn stood at (80, 126) instead of its assigned (80, 125) when the "first lamp shadow" step sampled the light. At that position it is outside the beam, and the receiver correctly had no shadow. The earlier shadow steps passed in that run. Why the drafted, held pawn moved is unknown. Runs 2 and 3 used the same DLL and added the pawn's job, draft and mental state to that log line. A stable CE release for 1.7 will need its own check.

## Precise lighting as the new-game default

After the runs above, new games with Harmony were changed to start in precise mode. The new package has MVID `9e84a374-81c0-4e8b-a9f8-2a3d5e396dae` and SHA-256 `02837be775ee595cc4bfd22ed9b109ab312e0b921a886d05ad72ada51a7b8674`. A disassembly comparison with the measured DLL showed one added method, which runs when a new game starts. The per-tick code is identical, so the performance run was not repeated.

| Check | Result |
| --- | --- |
| New game with Harmony starts in precise mode, then saves and reloads | [PASS](default-mode/precise.txt) |
| Endpoint mode chosen by the player survives a reload | [PASS](default-mode/legacy.txt) |
| Two maps, mode switching, and a save without a lighting mode opening in endpoint mode | [PASS](default-mode/lifecycle.txt) |
| New game without Harmony starts in endpoint mode | [PASS](default-mode/coordination-noharmony.txt) |
| Target sharing and alerts in precise mode | [PASS](default-mode/coordination-precise.txt) |
| Night only with Atmosphere Overhaul's sunrise and sunset | [PASS](default-mode/scenarios-ao.txt) |
| CE precise lighting, pawn shadows and optics | [PASS](default-mode/ce-precise.txt), [PASS](default-mode/ce-shadows.txt), [PASS](default-mode/ce-optics.txt) |
| CE with Atmosphere Overhaul, vanilla weather | [PASS](default-mode/runtime-ce-ao-vanilla-weather.txt) |
| CE with Atmosphere Overhaul, its default Simulator weather | [FAIL](default-mode/runtime-ce-ao-simulator.txt) |

The Simulator failure is not caused by the default change: the package from `3a5c6ca` [fails the same checks](default-mode/runtime-ce-ao-simulator-before.txt). The lamps never received power in that fixture, so it stopped before testing light. The cause is unknown.
