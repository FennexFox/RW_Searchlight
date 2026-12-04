# Phase 03: Qualify behavior and release timing

## Goal

- Qualify the candidate against release timing and lighting behavior.

## Scope

- Active release qualification targets RimWorld 1.7.5028 rev893, with separate vanilla performance and actual 1.7 Combat Extended functional requirements. The prior 1.6 and 1.7.5026 results remain historical records.

## Non-goals

- Visible quality reduction and speculative caching.

## Affected files

- Tests/Lighting, Tests/LightingPerformance, Tests/Visual and verification records.

## Implementation steps

- Run the release gate and crossings separately. If measurements warrant additional changes, measure cover discovery, intersection, invalidation or allocation independently before adoption.
- Record a ten-lamp four-workload 5028 baseline on runtime `169a161`, seed `SearchlightPerf`, 600 warmup / 3,600 measured ticks and three paired repeats. Preserve each command, game build, source, loaded MVID, raw result and the separate fixture and timing verdicts in the 5028 verification folder. Check those records before launching a run.
- Compare MovingTarget with optics profiling on and off. Attribute exclusive costs and record time outside the measured tick scopes. Capture allocation stacks in CrossingRotating before modifying allocation sites. Use the same 5028 scene and unprofiled endpoint/precise pairs when screening each bounded change.
- For changed rays compare final mesh buffers, ordered hits and transmission against a direct implementation. For changed sampling or invalidation check tracked and vacated cells, pickup/drop, overlapping glowers, doors, power, reload and offscreen/reentry rendering.

## Acceptance criteria

- Ten lamps must have paired median overhead below 10% and p95 below 20% in each of the four release workloads on RimWorld 1.7. Record any missed thresholds.
- Run the 72-window full fixture on the selected DLL after the four targeted workloads meet both limits. Verify three map unloads, terminal PASS and loaded MVID. A full-run failure sends the affected workload back to targeted investigation.
- On that DLL and game build, require actual Combat Extended precise lighting, pawn shadows and optics/night vision to pass. Record the CE package version and loaded assembly. Missing compatible CE blocks release independently of vanilla performance.

## Validation commands

- Tests/LightingPerformance/Run-LightingPerformance.ps1 -Full -RimWorldPath $game

## Manual smoke tests

- Check door movement, pawn pickup/drop, inward tracking, power recovery and map unload with the existing isolated profiles.

## Rollback risks

- Revert individual experiments that fail accuracy or show no repeatable improvement.

## Progress

- Collected five independent crossing runs per game version on candidate `169a161`. All 60 measured windows completed. The [candidate report](../../verification/issue-4/candidate/README.md) compares precise-mode median and p95 MSPT with `909523c`.

## Decision log

- Keep the ten-lamp gate as a within-session comparison against endpoint lighting. Crossing workloads use the prior precise implementation as their baseline and cannot qualify the release gate.
- A lock or movement assertion invalidates the full run even when the harness has already written timing rows. Keep interrupted trials outside release summaries.

## Outcomes / Retrospective

- The first complete 1.6.4871 run passed all 72 fixture windows and three unloads. Static (+15.07% median) and moving target (+70.47% median, +25.77% p95) exceeded the ten-lamp limits.

- RimWorld 1.7.5026 rev1164 completed 72 windows and three map unloads on runtime `169a161` and harness `8005717`. The fixture passed and all four ten-lamp workloads missed a timing limit. Reuse the [release results and crossing measurements](../../verification/issue-4/candidate/README.md) as the baseline for further implementation.
