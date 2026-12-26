# RimWorld 1.7.5028 MovingTarget profiler pair

## Setup

Both runs used the unchanged 169a161 runtime, MVID `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e`, on RimWorld 1.7.5028 rev893. The current harness checkout and fixture were held constant: seed `SearchlightPerf`, 10 lamps, 600 warmup ticks, 3,600 measured ticks, three repeats, and `MovingTarget`. This workload moves one tracked hostile pawn and pauses ambient pawn activity; `-PawnCount` is only used for the synthetic cover fixtures. The profiler-off run completed first; the profiler-on run added `-OpticsProfile`. Each run produced six sample rows, three map unloads, terminal `PASS`, and exit code 0.

## Paired whole-tick timings

Values are medians across the three repeats. `mean` is the fixture's mean DoSingleTick time per sample.

| Profiler | Mode | Median tick ms | P95 tick ms | Mean tick ms |
| --- | --- | ---: | ---: | ---: |
| Off | LegacyEndpoint | 0.10000 | 0.39020 | 0.17391 |
| Off | PreciseField | 0.14740 | 0.41680 | 0.21367 |
| On | LegacyEndpoint | 0.08740 | 0.27490 | 0.12527 |
| On | PreciseField | 0.15930 | 0.32010 | 0.18641 |

Within each run, the median of the three repeat-paired PreciseField versus LegacyEndpoint deltas was:

| Profiler | Median delta | P95 delta | Mean delta |
| --- | ---: | ---: | ---: |
| Off | +29.20% | +6.82% | +22.86% |
| On | +82.27% | +16.44% | +48.81% |

The median of repeat-paired profiler-on versus profiler-off changes was +5.4% median, +9.6% p95, and +6.7% mean for LegacyEndpoint; PreciseField changed +8.1%, -3.6%, and +4.1%. These runs do not provide a stable instrumentation-overhead estimate.

The dedicated profiler-off MovingTarget median/p95 delta was +29.20%/+6.82%, while the full four-workload baseline's MovingTarget row was +100.41%/+56.99%. The targeted run has a different workload chronology. Keep the full four-workload gate as the canonical release measurement; the paired diagnostic does not replace it.

## Exclusive stage attribution

For each profiler-on mode, these are medians of exclusive stage time summed over a 3,600-tick sample. Rows with zero time are omitted. Stage scopes are exclusive, so nested scopes are not counted twice.

| Mode | Stage | Exclusive ms/sample | Share of profiled stage time |
| --- | --- | ---: | ---: |
| PreciseField | Draw | 375.7196 | 32.4% |
| PreciseField | BuildShadowedMesh | 185.0344 | 16.0% |
| PreciseField | ShadowCapture | 173.0101 | 14.9% |
| PreciseField | CollectHits | 164.2001 | 14.2% |
| PreciseField | MeshUpload | 103.5238 | 8.9% |
| PreciseField | VisualHits | 49.9991 | 4.3% |
| PreciseField | BeamTrace | 31.3646 | 2.7% |
| PreciseField | LaneSort | 13.5115 | 1.2% |
| PreciseField | SampleLight | 15.7239 | 1.4% |
| PreciseField | Rebuild | 16.1562 | 1.4% |
| PreciseField | PawnPolling | 8.0656 | 0.7% |
| PreciseField | LaneConstruction | 7.0275 | 0.6% |
| PreciseField | ObstacleScan | 6.1864 | 0.5% |
| PreciseField | ShadowRefresh | 4.1984 | 0.4% |
| PreciseField | Update | 2.9511 | 0.3% |
| PreciseField | VisualBuild | 1.9411 | 0.2% |
| PreciseField | PawnInvalidation | 0.2105 | <0.1% |
| LegacyEndpoint | Draw | 46.4108 | 39.4% |
| LegacyEndpoint | BeamTrace | 19.5518 | 16.6% |
| LegacyEndpoint | MeshUpload | 15.2567 | 12.9% |
| LegacyEndpoint | Rebuild | 14.9115 | 12.6% |
| LegacyEndpoint | LaneConstruction | 6.6202 | 5.6% |
| LegacyEndpoint | ObstacleScan | 5.7458 | 4.9% |
| LegacyEndpoint | VisualBuild | 4.5106 | 3.8% |
| LegacyEndpoint | Update | 3.1755 | 2.7% |
| LegacyEndpoint | LaneSort | 0.9164 | 0.8% |
| LegacyEndpoint | ShadowRefresh | 0.8145 | 0.7% |

`DrawInclusive` includes the draw scope and its visual descendants, including `MeshUpload`, `VisualBuild`, `BuildShadowedMesh`, `VisualHits`, `CollectHits`, and shared `BeamTrace` calls. To estimate the part of DoSingleTick covered by other profiler scopes, each repeat uses the sum of all exclusive stage times minus its `DrawInclusive` time.

| Mode | Mean DoSingleTick ms | All exclusive scopes ms/sample | DrawInclusive ms/sample | All scopes minus DrawInclusive ms/sample | Residual ms/tick |
| --- | ---: | ---: | ---: | ---: | ---: |
| LegacyEndpoint | 0.12527 | 117.9138 | 80.6515 | 37.2623 | 0.11492 |
| PreciseField | 0.18641 | 1,157.9867 | 896.5494 | 261.9196 | 0.11365 |

Residual is the median across repeats of `meanMs - ((sum of exclusive stage times - DrawInclusive) / 3,600)`. The profiler counters reset at the measured-window boundary and are snapshotted outside DoSingleTick, so this residual is approximate. It represents DoSingleTick time outside the profiler scopes and is not a standalone vanilla-game cost. The similar residuals put most of the observed PreciseField difference in the measured scopes, led by ShadowCapture (173.0101 ms/sample) and BeamTrace (31.3646 ms/sample). DrawInclusive time is outside whole-tick timing.

Median stage call counts per measured sample:

| Stage | LegacyEndpoint | PreciseField |
| --- | ---: | ---: |
| Update | 36,010 | 36,010 |
| Rebuild | 32,965 | 34,429 |
| ShadowRefresh | 32,965 | 34,429 |
| ShadowCapture | 0 | 34,429 |
| ObstacleScan | 32,965 | 34,429 |
| BeamTrace | 56,075 | 106,170 |
| SampleLight | 0 | 34,320 |
| PawnPolling | 0 | 3,601 |
| PawnInvalidation | 0 | 312 |
| Draw | 8,620 | 9,030 |
| MeshUpload | 8,620 | 9,030 |
| BuildShadowedMesh | 0 | 9,030 |
| VisualHits | 0 | 539,303 |
| CollectHits | 0 | 579,163 |
| LaneConstruction | 17,240 | 9,030 |
| LaneSort | 862 | 9,030 |

## Durable files

- Profiler off raw, fixture, and gate: `moving-off-raw.txt`, `moving-off-fixture.txt`, `moving-off-gate.txt`
- Profiler on raw, fixture, and gate: `moving-on-raw.txt`, `moving-on-fixture.txt`, `moving-on-gate.txt`
- Full four-workload baseline: [baseline metadata](baseline-169a161-1.7-5028.md)

Both targeted runs passed their fixture checks. They did not enforce the full release timing gate because each covered only MovingTarget.
