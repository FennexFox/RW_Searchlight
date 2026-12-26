# Lighting performance harness

Run from the repository root after `build.ps1`:

```powershell
Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game
Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full
```

The default is a smoke fixture: 30 warmup ticks, 120 measured ticks, one repeat,
zero and one lamp, and the static workload. `-Full` uses the plan's 600 warmup
ticks, 3,600 measured ticks and three repeats for zero, ten and fifty lamps in
static, rotating, moving-target, toggled-door and tower-walls scenes. Each scene is measured
twice, with its lamps switched off (`LampsOff`) and switched on (`LampsOn`), so
the difference is the whole running cost of the lamps. The result files name the
condition in `mode=`. Both samples of a pair run on the same map in one isolated
quicktest session; the fixture also saves that map as
`lighting-performance-baseline` in the isolated profile. The first repeat
measures `LampsOff` first and each following repeat reverses the order, to limit
ordering bias. The fixture patches quicktest world generation with `-Seed` and
seeds the random starting-tile choice from the same value, then checks and
records the resulting world seed and map tile.

Switching conditions sets `CompPowerTrader.PowerOn` on each lamp, as a power
loss does, and respawns nothing. The walker, door toggling and crossing pawns
run the same way in both. After every measured tick, outside the timed part, the
harness checks that each lamp is operating in `LampsOn` and not operating in
`LampsOff`, and that `LampsOff` has no target locks and no published light.

A switched-off lamp still ticks a little, and the map still polls pawns for
shadows while lamps are built. `LampsOff` includes that work, so the pair's
difference does not count it. When the run also has a zero-lamp count, the
summary shows `LampsOff` against zero lamps in the `OffVsNoLamps` columns. They
are for information and never gated. The zero-lamp scene also has no walker,
doors, beam receivers, crossing pawns or cover blockers, so in the workloads
that use those, the columns include their cost.

The toggled-door scene spawns one receiver pawn at each beam endpoint. The
fixture suspends ticking on those pawns to hold their positions, checks them
before and after each sample, and removes them at the end of the case. The
receiver must be lit through an open door in `LampsOn` only.

In TowerWalls, towers sweep over a wall and a roofed building with fifty held pawns
around and inside it. The light must reach pawns in `LampsOn` only. Ambient pawns are held as in MovingTarget, in both conditions.

In MovingTarget the harness holds ambient pawns, pauses the storyteller and
wildlife spawning, and drives a seeded hostile pawn along six adjacent cells
with its native path follower. Switched-on lamps must all retain their lock
during sampling. The harness restores the ambient simulation when it leaves the
case.

The runner prints a `Result:` path before launching RimWorld. Each completed
window is appended there. For a full run, check the loaded assembly MVID, the
90 sample rows, three map unloads and the terminal fixture result before
interpreting the timing gate. An exit code of 1 also occurs when a complete
run misses the thresholds. The [issue #9 result](../../docs/verification/issue-9/result/README.md)
and the [candidate record](../../docs/verification/issue-4/candidate/README.md)
(crossing measurements) compare two lighting modes of the builds they measured,
not lamps off against on. The summary script does not read those result files.

`-ModPath` runs the harness against another copy of the mod, such as an older checkout.
The game must not have another copy installed, so run `install.ps1 -Remove` first.

Use `-WarmupTicks`, `-SampleTicks`, `-Repeats`, `-Counts` and `-Workloads` for
smaller targeted runs. Workload names are comma-separated values from
`Static,Rotating,MovingTarget,ToggledDoor,TowerWalls,CrossingStationary,CrossingRotating,CrossingTracking,NoCover,StaticCover,DenseCover`. The runner finds Harmony in the installation's Mods folder
or Steam Workshop (`294100/2009463077/<version>`); pass `-HarmonyPath` when it
is elsewhere.

The cover comparison uses the same one held hostile receiver at the endpoint
of every beam in all three workloads, with the same lamp positions and target
locks. The receiver is the lamp's manual target, so the light sampler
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

`-OpticsProfile` passes the bare `-ds-optics-profile` launch flag. The shipped DLL
has no profiler, so the runner builds a diagnostic DLL, uses it in the package
during the run and restores the shipped DLL afterwards
([DiagnosticBuild.ps1](../DiagnosticBuild.ps1)). If the run is killed before that,
run `package.ps1`. The other checks reject a diagnostic DLL. If
`package.ps1` replaces the DLL during the run, the runner keeps the new one and warns. An older checkout
passed with `-ModPath` that already contains the profiler is used as it is. Each measured sample then includes all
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

For each workload the gate pairs each `LampsOn` sample with its `LampsOff` sample
and takes the median of the three differences in milliseconds for median tick time
and p95 tick time. All five ten-lamp workloads must add less than 0.10 ms and
0.20 ms per tick, respectively. The same limits once applied to a
comparison of two lighting modes. They were kept in issue #10, so they now cover
almost the whole cost of the lamps. The comparison uses unrounded values.
Percentage changes are still printed for reference. They do not affect the
result: ticks in these scenes are short, so small timing shifts between runs
move the percentages a lot. The zero-lamp baseline
and fifty-lamp stress test are reported separately. The enforced gate also
requires a terminal `PASS;` record as the last nonempty line and rejects any
`FAIL;` record. Rerun the comparison on an existing result with:

```powershell
./Tests/LightingPerformance/Summarize-LightingPerformance.ps1 -ResultPath $result -EnforceGate
```
