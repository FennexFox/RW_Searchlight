# Results for issue #10

Measured on 2026-12-24 and 2026-12-25, after [issue #10](https://github.com/FennexFox/RW_Searchlight/issues/10) removed the endpoint lighting mode. Pawn lighting is meant to behave as before.

| Item | Value |
| --- | --- |
| Previous DLL | MVID `280a5b0f-3556-4dd2-8b1a-5c5bb55d7a6f`, SHA-256 `cd951f29e9334c0aa5b3bcb951526c0aab788efde7b8fab1fe33f627ce565896` |
| New DLL | MVID `0c3ff137-6d0e-4e48-a8f3-fd1a9d5cdac4`, SHA-256 `fa71185e3bb73656247643141ebefb5d9570fae87e832f7ca1126811ae4a9fd3` |
| Game | RimWorld 1.7.5041 rev1065, Harmony 3.0.5.0 |
| Combat Extended | 17.0, a development build at commit `ecf1f16dc` |
| PC | Intel Core Ultra 7 258V, Windows 11 build 26300, on AC power |

## Direct comparison with the previous build

A temporary harness, not kept in the repository, made one save with the previous DLL. Each DLL then loaded that save twice and ran the same 4,200 scripted ticks with the same random seeds. The scene had 12 lamps, 14 pawns, walls, doors and cover, and used pawn lighting throughout.

| Compared | Result |
| --- | --- |
| Log of light, aim, power, targets, pawns and beam meshes | Identical, 53,413 lines in each run |
| Beam mesh builds | 3,211 in every run |
| Save written at the end | The new DLL no longer writes `searchlightLightingMode`. The few other differing lines also differ between runs of the previous DLL |

This covers one scene without Combat Extended.

## Older saves

Each save opened in pawn lighting, with a glow of 0.5 on the pawn in the beam and no logged error about searchlights.

| Save | Origin |
| --- | --- |
| Endpoint mode | Written by an earlier build |
| Pawn lighting | Written by an earlier build |
| No lighting mode | The endpoint save with the lighting component removed |

`Run-Lighting.ps1 -Lifecycle` repeats the three cases with saves it edits itself. The endpoint light's Def was never saveable, so no save can contain one.

`Run-Coordination.ps1 -LegacySave` was not run. Its ten-lamp RimWorld 1.6 save no longer exists, and the mod has not been released, so older saves are not a requirement.

## Failed `GlowGrid` patch

`Run-Lighting.ps1 -PatchFailure` makes the patch fail. One error is logged, the beam is drawn, and the pawn in it gets no light. The save made in that state is lit when loaded normally. The settings window shows the message in English and Korean, and shows nothing extra when lighting works.

## Checks

These passed on the new DLL: build without warnings, geometry, `package.ps1`, and the following game checks.

| Runner | Cases |
| --- | --- |
| `Run-Lighting.ps1` | Default, `-Gameplay`, `-Lifecycle`, `-PatchFailure`, `-PawnShadows` |
| `Run-Lighting.ps1 -Case ce` | Default, `-Gameplay`, `-PawnShadows` |
| `Run-Coordination.ps1` | Default |
| `Run-Scenarios.ps1` | Default, `-AtmosphereOverhaul` |
| `Run-Visual.ps1` | Default, `-CombatExtended`, `-RenderedPerformance` |
| `Run-Optics.ps1` | Default |
| `Run-Runtime.ps1` | `vanilla`, `ce`, `ao`, `both` |

Several checks failed before they passed:

| Check | Cause |
| --- | --- |
| Runtime `vanilla` | The check compared the aim with the pawn's cell, but the lamp follows a walking pawn between cells |
| Runtime `both` | The target walked on past the checked sight lines. The saved map shows rock between it and the tower |
| Lighting `-Case ce -Gameplay` | The pawns stood just outside the beam's rounded end. After that was fixed, the game logged its own error about an insect hive on the random map |
| Lighting default | The sky was slightly above the darkness threshold at 1 am. The fixture now uses midnight |
| Lighting `-Case ce` | Unexplained. Once, light with the hue of fire or a torch reached the probe cell. Three repeats passed. The check now lists nearby lights when it fails |
| Lighting `-PawnShadows` | Unexplained. Once, empty ground was not dark. Three repeats passed. The check now lists nearby things when it fails |

## Performance

The baseline is now the same scene with the lamps switched off. Earlier records compared pawn lighting with endpoint lighting, so their values cannot be compared with these.

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full
```

The run was made twice. Values are medians of three paired differences, lamps on minus lamps off, in milliseconds per tick.

| Workload | 10 lamps, run 1, median / p95 | 10 lamps, run 2, median / p95 | 50 lamps, run 1, median / p95 | 50 lamps, run 2, median / p95 |
| --- | ---: | ---: | ---: | ---: |
| Static | +0.0117 / +0.0457 | +0.0086 / +0.0137 | +0.0312 / +0.0395 | +0.0304 / +0.0700 |
| Rotating | +0.0760 / +0.1230 | +0.0753 / +0.1348 | +0.3283 / +0.4090 | +0.3289 / +0.4010 |
| MovingTarget | +0.0348 / +0.1244 | +0.0420 / +0.0986 | +0.2054 / +0.2682 | +0.2292 / +0.3206 |
| ToggledDoor | +0.0068 / −0.0089 | +0.0054 / +0.0280 | +0.0194 / +0.0268 | +0.0195 / −0.0337 |

The limits stay at 0.10 ms added median and 0.20 ms added p95 for ten lamps. Both runs met them in all four workloads and exited 0. The highest ten-lamp values were 0.0760 ms and 0.1348 ms. The 50-lamp values have no limit.

A switched-off lamp still ticks and pawn shadow polling still runs, so that small part is not counted. Static and Rotating have no pawns in the beams. Retained managed memory after three map unloads was 4.2 MiB in both runs.

The two DLLs also ran in the order new, old, old, new with ten lamps and five repeats per run. Values are medians of ten paired differences.

| Workload | Previous DLL, median / p95 / mean | New DLL, median / p95 / mean |
| --- | ---: | ---: |
| Static | +0.0099 / −0.0010 / +0.0059 | +0.0080 / −0.0012 / +0.0092 |
| Rotating | +0.0756 / +0.1466 / +0.0885 | +0.0717 / +0.1324 / +0.0794 |
| MovingTarget | +0.0416 / +0.0723 / +0.0447 | +0.0362 / +0.1261 / +0.0404 |
| ToggledDoor | +0.0088 / +0.0203 / +0.0092 | +0.0064 / +0.0105 / +0.0053 |

Medians are not higher on the new DLL. The p95 for MovingTarget is higher, but its mean is lower, and the direct comparison found the same work in both. Single p95 differences ranged from 0.035 to 0.142 ms in this workload.

Raw samples: [run 1](full-raw-1.txt), [run 2](full-raw-2.txt). The local temporary folder is replaced with `%TEMP%`.
