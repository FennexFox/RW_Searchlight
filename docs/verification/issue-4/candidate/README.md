# Issue #4 candidate measurements

Candidate source commit: `169a16159923bdff9ee533f7ee8cdb4d2db15c72`.
The loaded DLL MVIDs were 1.6 `4796a250-2fdb-40e8-9bbf-56f0d66cc1dd` and 1.7 `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e`.
All timing values are whole-tick milliseconds from the retained harness output. Historical comparison source: [`909523c` baselines](../baseline/README.md).

## Full 10-lamp release matrix

The valid 1.6 full run used RimWorld 1.6.4871 rev590, 600 warmup ticks, 3,600 measured ticks, three repeats, counts 0/10/50, and the four listed workloads. It produced all 72 samples and terminal `PASS;` with the expected MVID. The controller exited 1 because the 10-lamp timing gate failed. The historical 1.6 Full baseline reports rev591; both runs used Core, Harmony, Searchlight, and the performance harness. The 1.7 full suite has no valid release result in this collection.

Each cell below is the median of three paired `PreciseField` versus `LegacyEndpoint` percentage changes: whole-tick median / p95. The release budget is +10% / +20%.

| Workload | `909523c` baseline overhead | `169a161` candidate overhead | Candidate gate |
| --- | ---: | ---: | --- |
| Static | +240.6% / +147.7% | +15.1% / +14.0% | Fail: median |
| Rotating | +823.1% / +557.0% | -9.0% / +6.8% | Pass |
| MovingTarget | +1270.1% / +600.7% | +70.5% / +25.8% | Fail: median and p95 |
| ToggledDoor | +66.1% / +36.5% | +4.8% / +3.2% | Pass |

Sources: [candidate 1.6 full raw](full-169a161-1.6-raw.txt), [candidate controller record](controller-failure-full-1.6.txt), and [baseline 1.6 full raw](../baseline/full-909523c-1.6-raw.txt). The candidate allocation-counter control failed (`allocatedBytes=0`; expected at least 524,288), so its allocation fields are excluded.

## Independent crossing runs

Each version passed five independent launches (30/30 paired samples), using 600 warmup and 2,400 measured ticks per launch. The ten-lamp `SearchlightPawnCrossings` runs paired endpoint and precise modes on the same map in each process. Baseline and candidate crossing environments matched: 1.6.4871 rev590 and 1.7.5026 rev1164, with Core, Harmony, Searchlight, and the performance harness.

The precise timing cell gives the historical baseline median/p95 followed by the candidate median/p95, then the candidate change versus baseline. The last column is the candidate's paired precise-versus-endpoint overhead median/p95 across launches.

| Game | Workload | Precise median/p95 ms: baseline → candidate (change) | Candidate paired overhead |
| --- | --- | ---: | ---: |
| 1.6 | CrossingStationary | 0.82/1.70 → 0.33/0.72 (-59.4% / -57.8%) | +9.2% / +5.5% |
| 1.6 | CrossingRotating | 6.70/11.41 → 0.64/1.15 (-90.5% / -89.9%) | -0.3% / +1.7% |
| 1.6 | CrossingTracking | 3.59/4.15 → 0.47/0.78 (-87.0% / -81.3%) | +25.9% / +20.7% |
| 1.7 | CrossingStationary | 0.52/1.20 → 0.31/0.75 (-40.1% / -37.7%) | -16.7% / -17.1% |
| 1.7 | CrossingRotating | 0.96/1.47 → 0.29/0.57 (-69.4% / -61.3%) | -3.1% / -5.5% |
| 1.7 | CrossingTracking | 0.52/0.69 → 0.23/0.41 (-56.5% / -40.6%) | +18.3% / +12.5% |

Candidate sources: [1.6 crossing raw](crossings-169a161-1.6-independent-runs-raw.txt) and [1.7 crossing raw](crossings-169a161-1.7-independent-runs-raw.txt). Historical sources: [1.6 crossing raw](../baseline/crossings-909523c-1.6-independent-runs-raw.txt) and [1.7 crossing raw](../baseline/crossings-909523c-1.7-independent-runs-raw.txt).

The 1.7 allocation probe passed in all launches. Median precise-mode allocation per 2,400-tick sample was 184.8→78.3 MiB for Stationary, 155.6→599.5 MiB for Rotating, and 398.0→413.1 MiB for Tracking (`909523c`→`169a161`). Rotating Gen0/Gen1 collections increased from 13/6 to 49/39. The 1.6 allocation probe failed in every launch, so those allocation measurements are not usable. Allocation is whole-thread activity, not a mod-only measurement.

## Excluded attempts

The earlier 1.7 full capture, retry, and final capture were invalid with 49/72, 40/72, and 53/72 samples; each failed a moving-target fixture check. Those runs used rev1164 with Core, Harmony, Searchlight, and the performance harness; the historical 1.7 Full baseline also enabled Biotech and Odyssey, so full-suite environment parity is not established. Raw outputs: [initial](full-169a161-1.7-raw.txt), [retry](full-169a161-1.7-retry-raw.txt), [final](full-169a161-1.7-final-raw.txt); controller records: [initial](controller-failure-full-1.7.txt), [retry](controller-failure-full-retry-1.7.txt), [final](controller-failure-full-final-1.7.txt). A later driven 1.7 attempt reached 50/72 samples and passed six 10-lamp windows, then failed in the first 50-lamp precise MovingTarget sample when the target became unspawned; no gate evaluation was made. Its [compact raw output](full-169a161-1.7-driven-invalid-raw.txt) is retained. The latest driven 1.6 attempt was invalid at 43/72 samples: its 10-lamp MovingTarget `LegacyEndpoint` sample ended with the target missing after 11 moves. See its [compact raw output](full-169a161-1.6-driven-invalid-raw.txt). The earlier 1.6 retry and final captures were also invalid (42/72 and 43/72 samples, each with a fixture failure): [retry raw](full-169a161-1.6-retry-raw.txt), [final raw](full-169a161-1.6-final-raw.txt), [retry controller record](controller-failure-full-retry-1.6.txt), [final controller record](controller-failure-full-final-1.6.txt). The first crossing controller attempts emitted no result files ([1.6](controller-failure-cross-1.6.txt), [1.7](controller-failure-cross-1.7.txt)); only the five-launch crossing sets above are included in the summaries.

The retained 1.6 full suite is fixture-valid but does not meet the timing gate; the later driven rerun failed its fixture and does not replace it. No full 1.7 result has passed fixture validation for the release matrix.
