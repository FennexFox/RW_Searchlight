# Results for issue #47

Checked on 2026-12-26 for [issue #47](https://github.com/FennexFox/RW_Searchlight/issues/47). Lights pass over hostiles that sleep or are dormant, and follow one that flees in panic only while there is no other.

| Item | Value |
| --- | --- |
| DLL | MVID `b8658ae9-c287-4f3d-bd24-80f90a9d3a9d`, SHA-256 `e60354693796b0ea2baf8070821787e8ea37fdb26b82049e49e345749b53e637` |
| Build before the change | MVID `16417d3a-7223-446a-b229-397b33659e51` |
| Game | RimWorld 1.7.5041 with Harmony 3.0.5.0 |

## Before the change

A light locked onto a sleeping hostile, and onto a dormant mechanoid. The mechanoid was dormant without a sleeping job, so `Pawn.Awake()` alone does not cover it. The game still counted it as hostile.

## Choices

- A target chosen by hand stays while it sleeps, is dormant or flees.
- A fleeing hostile ranks below every other one, before visibility and target sharing. A light leaves it at the first scan that finds another, without the usual hold.
- A fleeing hostile that is alone still wakes a light on standby. The rules for alerts were not changed for it.
- Only the panic state counts as fleeing. Raiders who leave with loot or a captive are not in it.
- Insects that defend their hive and prisoners who break out are still detected.

## Checks

| Command | Result |
| --- | --- |
| `build.ps1`, `package.ps1` | No errors. The package was verified |
| `Run-Coordination.ps1` | Passed. The fresh phase covers sleeping and fleeing hostiles in all three policies with turret and tower, standby with a fleeing hostile, falling asleep and waking, a target chosen by hand, and a dormant mechanoid with Independent. The reload phase checks saved lamps, a target, alerts and light, and none of these cases |
| `Run-Scenarios.ps1`, also with `-Operator` | Passed |

A sleeping or fleeing target at the moment of saving was not tested, nor were sleeping, dormant and fleeing hostiles with Combat Extended.

## After merging #52

The branch was rebuilt with the walking speed change from `develop`. That DLL has MVID `5c57f158-954e-4a4d-88a4-e4119b0a87b3`, SHA-256 `4c8c8d287fbd82f8f3b2c54458d7760bc7bd29baf9513a89d9f00bd024994c86`. With it, these passed: `build.ps1`, `package.ps1`, `Run-Coordination.ps1`, `Run-Scenarios.ps1` also with `-Operator`, `Run-Optics.ps1 -Check Walk` with and without Combat Extended, and `Run-Optics.ps1 -Check Suppression`.

## After the review

A target chosen by hand raised no alert when it woke if no other light picked it up, because the lock did not change. It now raises one, under the usual rules for repeated alerts. The new check for this failed with the DLL above and passes with the final one: MVID `6b61ccff-4613-4155-980c-932aa74ea1e6`, SHA-256 `1176123dc453c963d0996123e3661b1442959de9e64e45cee8936389f94d0bca`.

With the final DLL, `build.ps1`, `package.ps1`, `Run-Coordination.ps1` and `Run-Scenarios.ps1`, also with `-Operator`, passed. The Combat Extended and performance runs were not repeated.

## Performance

`Run-LightingPerformance.ps1 -Full` with DLL `5c57f158` exited 0 with 90 samples and three map unloads. All five workloads with ten lamps met the limits of 0.10 ms median and 0.20 ms p95. Values are what the lamps add per tick, in ms. The limits do not apply to 50 lamps.

| Workload | 10 lamps, median / p95 | 50 lamps, median / p95 |
| --- | ---: | ---: |
| Static | +0.0132 / +0.0174 | +0.0350 / -0.0196 |
| Rotating | +0.0540 / +0.0441 | +0.2478 / +0.3010 |
| MovingTarget | +0.0886 / +0.1005 | +0.3860 / +0.4545 |
| ToggledDoor | +0.0073 / -0.0337 | +0.0268 / +0.0081 |
| TowerWalls | +0.0634 / +0.0582 | +0.2896 / +0.4164 |

MovingTarget is higher than the +0.0577 / +0.0550 in the [issue #12 result](../issue-12/README.md). The full run was not made with the build just before this change, so the cause is not known.

### Short comparison with the build before

Made before the merge, with DLL `b8658ae9`.

`Run-LightingPerformance.ps1 -Counts 10 -Workloads MovingTarget -Repeats 4 -WarmupTicks 300 -SampleTicks 1800`, five runs for each DLL, alternating. Values are what the lamps add per tick, in ms.

| DLL | Median, mean of five (range) | p95, mean of five (range) |
| --- | --- | --- |
| Before | 0.148 (0.125 to 0.173) | 0.196 (0.168 to 0.245) |
| After | 0.198 (0.149 to 0.247) | 0.260 (0.200 to 0.321) |

- Both builds are over the median limit of 0.10 ms in every one of these runs. They are shorter than the full run above, and the first two repeats were still two to three times as slow as the last two.
- The map differs between runs. The cells of light computed ranged from about 17,000 to 43,000 for each sample. The two slowest runs of the new build had about 40,000 or more, and only one run of the old build had more than 27,000.
- The check that runs every tick for each light (`RetainedTarget`) took a median of 111 and 157 ns before and 114 and 120 ns after. For ten lights that is about 0.001 ms, so it does not explain the difference above. The work done at each scan was not timed on its own.
