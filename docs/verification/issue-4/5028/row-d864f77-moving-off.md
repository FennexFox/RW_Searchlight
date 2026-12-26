# MovingTarget row traversal experiment

RimWorld 1.7.5028 rev893, Harmony 3.0.4.0, Core, seed `SearchlightPerf`, 10 lamps, 600 warmup and 3,600 measured ticks. The optics profiler was off. Each of the three repeats paired LegacyEndpoint and PreciseField, alternating order. The test mirror used the installed game's executable, assets and runtime under a separate Mods directory. Its staging helper verified the candidate DLL MVID `d7c0f6ee-af85-487a-90d1-679a60356206`.

Candidate source `d864f7774042897aa24be7e483778313d08c8b69` clips existing shadow scan rows to the map bounds before visiting cells and uses direct grid indices. It retains cell visit order, the live grids, the original cover predicate and strongest-cover selection.

| Repeat | Unchanged endpoint median / p95 (ms) | Row-scan endpoint median / p95 (ms) | Unchanged precise median / p95 (ms) | Row-scan precise median / p95 (ms) |
| --- | ---: | ---: | ---: | ---: |
| 1 | 0.2445 / 0.5228 | 0.2471 / 0.4946 | 0.2587 / 0.4996 | 0.2597 / 0.4791 |
| 2 | 0.0820 / 0.2415 | 0.0767 / 0.2215 | 0.1474 / 0.3320 | 0.1513 / 0.3193 |
| 3 | 0.1000 / 0.3902 | 0.0666 / 0.2003 | 0.1292 / 0.4168 | 0.1325 / 0.3108 |

The harness passed all six windows and reported three map unloads. The median of paired overheads was +97.26% for the median and +44.15% for p95, exceeding both release limits for MovingTarget. Absolute precise medians were slightly higher across all three repeats, and absolute precise p95 was lower. Endpoint variation between launches limits attribution. The run did not establish a whole-tick median benefit from this change.

[Unchanged focused fixture](moving-off-fixture.txt) · [Row-scan fixture](row-d864f77-moving-off-fixture.txt) · [Controller output](row-d864f77-moving-off-raw.txt) · [Command and identity](row-d864f77-moving-off-meta.txt)
