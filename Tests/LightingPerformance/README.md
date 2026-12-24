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

In MovingTarget the harness holds ambient pawns, pauses the storyteller and
wildlife spawning, and drives a seeded hostile pawn along six adjacent cells
with its native path follower. All counted lamps must retain their lock during
sampling. The harness restores the ambient simulation when it leaves the case.

The runner prints a `Result:` path before launching RimWorld. Each completed
window is appended there. For a full run, check the loaded assembly MVID, the
72 sample rows, three map unloads and the terminal fixture result before
interpreting the timing gate. An exit code of 1 also occurs when a complete
run misses the thresholds. The [1.7.5041 record](../../docs/verification/issue-4/5041/README.md) has
the current full run. The [candidate record](../../docs/verification/issue-4/candidate/README.md)
has the separate crossing measurements.

Use `-WarmupTicks`, `-SampleTicks`, `-Repeats`, `-Counts` and `-Workloads` for
smaller targeted runs. Workload names are comma-separated values from
`Static,Rotating,MovingTarget,ToggledDoor,CrossingStationary,CrossingRotating,CrossingTracking,NoCover,StaticCover,DenseCover`. The runner finds Harmony in the installation's Mods folder
or Steam Workshop (`294100/2009463077/<version>`); pass `-HarmonyPath` when it
is elsewhere.

The cover comparison uses the same one held hostile receiver at the endpoint
of every beam in all three workloads, with the same lamp positions and target
locks. The receiver is the lamp's manual target, so the precise sampler
excludes that pawn's own body from its shadow. `NoCover` places no explicit
blockers, `StaticCover` places one granite chunk on each beam, and `DenseCover`
places two chunks, two positive-opacity plants, and one sandbag on each beam. The
fixture logs the receiver cells and each blocker definition/cell, then checks
that the objects remain spawned, have positive opacity, and leave a clear path
to the receiver.

`-PawnCount` controls the total number of harness pawns in these three scenes.
One pawn is used as the tracked receiver for each lamp; any remaining pawns
stay held in the same off-beam area in all three workloads. Set it to at least
the maximum lamp count in `-Counts`. For example, compare ten fixed lights
with fifty pawns:

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Counts 10 -PawnCount 50 -Workloads 'NoCover,StaticCover,DenseCover' -OpticsProfile
```

`-OpticsProfile` passes the bare `-ds-optics-profile` launch flag and requires
an instrumented Searchlight assembly. Each measured sample then includes all
profiler counters and each stage's calls, inclusive ticks, and exclusive ticks.
The sample records the Stopwatch frequency and whether the existing beam and
GlowGrid diagnostics were active; it also reports shadow-index availability
when the instrumented assembly exposes it. Counters are reset at the start of
each measured window, so sample-generation counters remain zero if a static
beam's light sample did not need to refresh during that window.
`Summarize-LightingPerformance.ps1` prints
medians for selected counters and stage timings; the raw sample records retain
the complete counter and stage set.

The allocation counter is checked before fixture setup by measuring a positive
control that allocates eight 64 KiB arrays. `allocationCounterControl=passed`
means per-thread allocation deltas are used. If the runtime lacks the API or
the control does not register the expected bytes, results are labeled
`managedHeapEstimate` instead.

The Combat Extended option was used for the same receiver-count comparison on
RimWorld 1.6. The runner rejects it on 1.7, where it has not been checked. When
enabled, the runner adds the CE package to its isolated mod list and
finds it in `Mods` or Workshop; pass `-CombatExtendedPath` if installed
elsewhere. The profiler includes CE's neighboring-cell receiver-test counter
when the instrumented assembly exposes it.

```powershell
./Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -CombatExtended -Counts 10 -PawnCount 50 -Workloads 'NoCover,StaticCover,DenseCover' -OpticsProfile
```

The targeted pawn-crossing workloads use ten seed-derived pawns, one per lamp
lane, moving back and forth across each beam. Stationary and rotating fixtures
use player-faction pawns so sweep lights keep rotating; the tracking fixture
uses hostile pawns and assigns one target to each lamp. The workloads cover
fixed stationary lamps, rotating lamps and lamps tracking their assigned pawn.
Run all three with ten lamps using the same seed and window:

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
takes the median of the three differences in milliseconds for median tick time
and p95 tick time. All four ten-lamp workloads must add less than 0.10 ms and
0.20 ms per tick, respectively. The comparison uses unrounded values.
Percentage changes are still printed for reference. They do not affect the
result: endpoint ticks in these scenes take about 0.1 ms, so small timing
shifts between runs move the percentages a lot. The zero-lamp baseline
and fifty-lamp stress test are reported separately. The enforced gate also
requires a terminal `PASS;` record as the last nonempty line and rejects any
`FAIL;` record. Rerun the comparison on an existing result with:

```powershell
./Tests/LightingPerformance/Summarize-LightingPerformance.ps1 -ResultPath $result -EnforceGate
```
