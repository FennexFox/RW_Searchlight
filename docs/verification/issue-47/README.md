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
| `Run-Coordination.ps1` | Passed, fresh and after reloading. It covers all three policies, turret and tower, standby, falling asleep and waking, a target chosen by hand, a dormant mechanoid and fleeing hostiles |
| `Run-Scenarios.ps1`, also with `-Operator` | Passed |

A sleeping or fleeing target at the moment of saving was not tested, nor was Combat Extended with this change. The full performance run was not repeated.

## Cost

`Run-LightingPerformance.ps1 -Counts 10 -Workloads MovingTarget -Repeats 4 -WarmupTicks 300 -SampleTicks 1800`, five runs for each DLL, alternating. Values are what the lamps add per tick, in ms.

| DLL | Median, mean of five (range) | p95, mean of five (range) |
| --- | --- | --- |
| Before | 0.148 (0.125 to 0.173) | 0.196 (0.168 to 0.245) |
| After | 0.198 (0.149 to 0.247) | 0.260 (0.200 to 0.321) |

- Both builds are over the median limit of 0.10 ms in every one of these runs. They are shorter than the full run that the limits are meant for, and the first two repeats were still two to three times as slow as the last two.
- The map differs between runs. The cells of light computed ranged from about 17,000 to 43,000 for each sample. The two slowest runs of the new build had about 40,000 or more, and only one run of the old build had more than 27,000.
- The check that runs every tick for each light (`RetainedTarget`) took a median of 111 and 157 ns before and 114 and 120 ns after. For ten lights that is about 0.001 ms, so it does not explain the difference above. The work done at each scan was not timed on its own.
