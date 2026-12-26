# RimWorld 1.7.5028 release qualification

Current results are in the [1.7.5041 record](../5041/README.md).

## Results on this build

The vanilla release target is four ten-lamp workloads that each add less than 0.10 ms to median tick time and 0.20 ms to p95 over endpoint lighting, using the median of three pairs. The limits were 10% and 20% until 2026-12-24, and the outcomes in the next table use those percentages. Qualification requires a full 72-window fixture and three passing Combat Extended checks on the selected DLL. All timings below use rev893.

| Runtime source | Measurement | Outcome |
| --- | --- | --- |
| `169a161` | [Ten-lamp baseline](baseline-169a161-1.7-5028.md) | 24 completed windows. Rotating passed. Static, MovingTarget and ToggledDoor missed one or both limits. |
| `169a161` | [Matched MovingTarget profiler runs](moving-target-profiler-1.7-5028.md) | Cover capture dominates the additional simulation time. The profiler-off and profiler-on runs both reached terminal fixture PASS. |
| `d864f77` | [Direct grid row traversal](row-d864f77-moving-off.md) | Comparable precise median tick times to the unchanged scanner. No demonstrated median gain. |
| `f3546f2` | [Receiver candidate reuse](receiver-f3546f2-moving-off.md) | Reduced sample-generation time, but missed the paired MovingTarget timing limits. |
| `68f4423` | [Writable mesh upload and allocation stacks](allocations/README.md) | Precise rotating-crossing whole-thread allocation fell from 143,116,944 to 17,330,144 bytes per 2,400 ticks. The four-workload screen passed ToggledDoor only. |

### Results under the millisecond limits

Recalculated from the retained 24-window runs. Each cell is added median / p95 time per tick in ms.

| Runtime source | Static | Rotating | MovingTarget | ToggledDoor | Within limits |
| --- | ---: | ---: | ---: | ---: | --- |
| `169a161` | +0.016 / +0.073 | −0.030 / −0.224 | +0.074 / +0.186 | +0.020 / +0.070 | Yes |
| `68f4423` | +0.013 / +0.024 | +0.022 / +0.059 | +0.056 / +0.082 | +0.006 / −0.007 | Yes |

These are screening runs. The full 72-window run followed on [1.7.5041](../5041/README.md). For comparison, the earlier 1.7 precise implementation `909523c` added 0.428 / 0.602 ms in MovingTarget and 0.484 / 0.641 ms in Rotating, which fails.

The [CE package record](ce.md) identifies the actual 1.7 development build. For the upload-only candidate, the [QA execution log](upload-qa/status.txt) identifies the command and MVID for each fixture. Later experiments with a different MVID require their own qualifying results. A passing fixture and a passing timing gate are separate verdicts.
