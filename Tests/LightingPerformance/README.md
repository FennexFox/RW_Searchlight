# Lighting performance harness

Run from the mod root after building the matching mod assembly:

```powershell
Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game
Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full
```

The default is a smoke fixture: 30 warmup ticks, 120 measured ticks, one repeat,
zero and one lamp, and the static workload. `-Full` uses the plan's 600 warmup
ticks, 3,600 measured ticks and three repeats for zero, ten and fifty lamps in
static, rotating, moving-target and toggled-door scenes. Each mode pair runs on
the same map in one isolated quicktest session; the fixture also saves that map
as `lighting-performance-baseline` in the isolated profile. Odd-numbered
repeats reverse mode order to limit ordering bias. The fixture patches quicktest
world generation with `-Seed` and seeds the random starting-tile choice from the
same value, then checks and records the resulting world seed and map tile.
The toggled-door scene spawns one receiver pawn at each beam endpoint for
both lighting modes. The fixture suspends ticking on those pawns to hold
their positions, checks them before and after each sample, and removes
them at the end of the case.

Use `-WarmupTicks`, `-SampleTicks`, `-Repeats`, `-Counts` and `-Workloads` for
smaller targeted runs. Workload names are comma-separated values from
`Static,Rotating,MovingTarget,ToggledDoor,CrossingStationary,CrossingRotating,CrossingTracking`. The runner finds Harmony in the installation's Mods folder
or Steam Workshop (`294100/2009463077/<version>`); pass `-HarmonyPath` when it
is elsewhere.

The targeted pawn-crossing workloads use ten seed-derived pawns, one per lamp
lane, moving back and forth across each beam. Stationary and rotating fixtures
use player-faction pawns so sweep lights keep rotating; the tracking fixture
uses hostile pawns and assigns one target to each lamp. The workloads cover
fixed stationary lamps, rotating lamps and lamps tracking their assigned pawn.
Run all three with ten lamps using the same seed and window on each game version:

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Seed SearchlightPawnCrossings -WarmupTicks 600 -SampleTicks 1200 -Repeats 3 -Counts 10 -Workloads 'CrossingStationary,CrossingRotating,CrossingTracking'
```

Each sample logs median and p95 whole-tick time, pawn cell moves, beam mesh
pose rebuilds per move, and (when the runtime exposes them) shadow invalidation
rebuilds and affected lamps per move. The crossing summary reports medians
across repeats. Older baseline assemblies without shadow invalidation counters
are marked `unsupported`; their beam mesh rebuild rate is still recorded.

Each sample records per-tick whole `DoSingleTick` median, p95 and mean, GC
allocation deltas (or a managed-heap estimate on runtimes without per-thread
allocation counters), collection counts, working-set change, beam sample-generation,
aggregation, invalidation-queue and deferred GlowGrid flush timings, plus cell
counts. Allocation and collection snapshots bracket the first and last measured
ticks. Working-set reads occur outside those snapshots so the process-query
allocation is excluded from the GC delta. A nonpositive or failed working-set
read is reported as `unavailable`, including its delta. The result also records
three temporary map creation/removal cycles and the retained managed-memory
delta after collection. The runner uses a unique
save-data profile and temporary mod junctions, then removes only junctions it
created. It leaves the profile and result file under `%TEMP%` for review.

For each workload the gate pairs each precise run with its legacy run and
takes the median of the three percentage changes for median tick time and
p95 tick time. All four ten-lamp workloads must stay below 10% and 20%,
respectively. The comparison uses unrounded values. The zero-lamp baseline
and fifty-lamp stress test are reported separately. The enforced gate also
requires a terminal `PASS;` record as the last nonempty line and rejects any
`FAIL;` record. Rerun the comparison on an existing result with:

```powershell
./Tests/LightingPerformance/Summarize-LightingPerformance.ps1 -ResultPath $result -EnforceGate
```
