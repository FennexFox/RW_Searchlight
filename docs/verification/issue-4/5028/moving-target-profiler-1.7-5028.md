# RimWorld 1.7.5028 MovingTarget profiler pair

## Setup

Both runs used the unchanged 169a161 runtime, MVID `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e`, on RimWorld 1.7.5028 rev893. The current harness checkout and fixture were held constant: seed `SearchlightPerf`, 10 lamps, 50 harness pawns, 600 warmup ticks, 3,600 measured ticks, three repeats, and `MovingTarget`. The profiler-off run completed first; the profiler-on run added `-OpticsProfile`. Each run produced six sample rows, three map unloads, terminal `PASS`, and exit code 0.

## Paired whole-tick timings

Values are medians across the three repeats. `mean` is the fixture's mean DoSingleTick time per sample.

| Profiler | Mode | Median tick ms | P95 tick ms | Mean tick ms |
| --- | --- | ---: | ---: | ---: |
| Off | LegacyEndpoint | 0.10000 | 0.39020 | 0.17391 |
| Off | PreciseField | 0.14740 | 0.41680 | 0.21367 |
| On | LegacyEndpoint | 0.08740 | 0.27490 | 0.12527 |
| On | PreciseField | 0.15930 | 0.32010 | 0.18641 |

Within each run, PreciseField versus LegacyEndpoint was:

| Profiler | Median delta | P95 delta | Mean delta |
| --- | ---: | ---: | ---: |
| Off | +47.4% | +6.8% | +22.9% |
| On | +82.3% | +16.4% | +48.8% |

The profiler-on/off change was inconsistent across timing statistics: for LegacyEndpoint the median, p95, and mean fell by 12.6%, 29.5%, and 28.0%; for PreciseField the median rose 8.1% while p95 and mean fell 23.2% and 12.8%. These runs do not provide a stable instrumentation-overhead estimate.

The dedicated profiler-off MovingTarget median/p95 delta was +47.4%/+6.8%, while the full four-workload baseline's MovingTarget row was +100.41%/+56.99%. The targeted run has a different workload chronology. Keep the full four-workload gate as the canonical release measurement; the paired diagnostic does not replace it.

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

`Draw`, `MeshUpload`, `VisualBuild`, `BuildShadowedMesh`, `VisualHits`, `CollectHits`, `LaneConstruction`, and `LaneSort` can run in map drawing callbacks outside the measured DoSingleTick interval. They are excluded from the residual calculation below.

| Mode | Mean DoSingleTick ms | Tick-side exclusive scopes ms/sample | Scopes ms/tick | Residual ms/tick |
| --- | ---: | ---: | ---: | ---: |
| LegacyEndpoint | 0.12527 | 44.1991 | 0.01228 | 0.11299 |
| PreciseField | 0.18641 | 257.8477 | 0.07162 | 0.11479 |

Residual is the median across repeats of `meanMs - (tick-side exclusive stage ms / 3,600)`. It represents DoSingleTick time outside the listed profiler scopes; it is not a standalone vanilla-game cost. The similar residuals put most of the observed PreciseField difference in the measured tick-side scopes, led by ShadowCapture (173.0101 ms/sample) and BeamTrace (31.3646 ms/sample). Drawing stages add substantial measured work but are not included in whole-tick timing.

## Durable files

- Profiler off raw, fixture, and gate: `moving-off-raw.txt`, `moving-off-fixture.txt`, `moving-off-gate.txt`
- Profiler on raw, fixture, and gate: `moving-on-raw.txt`, `moving-on-fixture.txt`, `moving-on-gate.txt`
- Full four-workload baseline: [baseline metadata](baseline-169a161-1.7-5028.md)

Both targeted runs passed their fixture checks. They did not enforce the full release timing gate because each covered only MovingTarget.
