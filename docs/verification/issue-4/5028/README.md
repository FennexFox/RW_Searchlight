# RimWorld 1.7.5028 release qualification

## Resume from these results

The vanilla release target is four ten-lamp workloads below 10% median and 20% p95 overhead against endpoint lighting in each paired run summary. Qualification requires a full 72-window fixture and three passing Combat Extended checks on the selected DLL. All timings below use rev893.

| Runtime source | Measurement | Outcome |
| --- | --- | --- |
| `169a161` | [Ten-lamp baseline](baseline-169a161-1.7-5028.md) | 24 completed windows. Rotating passed. Static, MovingTarget and ToggledDoor missed one or both limits. |
| `169a161` | [Matched MovingTarget profiler runs](moving-target-profiler-1.7-5028.md) | Cover capture dominates the additional simulation time. The profiler-off and profiler-on runs both reached terminal fixture PASS. |
| `d864f77` | [Direct grid row traversal](row-d864f77-moving-off.md) | Comparable precise median tick times to the unchanged scanner. No demonstrated median gain. |
| `f3546f2` | [Receiver candidate reuse](receiver-f3546f2-moving-off.md) | Reduced sample-generation time, but missed the paired MovingTarget timing limits. |
| `68f4423` | [Writable mesh upload and allocation stacks](allocations/README.md) | Precise rotating-crossing whole-thread allocation fell from 143,116,944 to 17,330,144 bytes per 2,400 ticks. The four-workload screen passed ToggledDoor only. |

The [CE package record](ce.md) identifies the actual 1.7 development build. For the upload-only candidate, the [QA execution log](upload-qa/status.txt) identifies the command and MVID for each fixture. Later experiments with a different MVID require their own qualifying results. A passing fixture and a passing timing gate are separate verdicts.
