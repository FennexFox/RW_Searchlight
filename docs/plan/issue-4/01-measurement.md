# Phase 01: Attribute optics and rendering costs

## Goal

- Attribute tick and frame costs and reproduce the two independent baselines.

## Scope

- Use matched seeds, maps, mode pairs, game versions, and scaled pawn/cover populations.

## Non-goals

- Changes to light or shadow behavior.

## Affected files

- Optics diagnostics, performance harness, verification records.

## Implementation steps

- Count coarse nested stages, verify the allocation counter with a positive control, and keep normal runs free of enabled instrumentation.

## Acceptance criteria

- Each full fixture has 72 completed windows and three map unloads. Crossing comparisons use 600 warmup ticks, 2400 measured ticks and five repeats.

## Validation commands

- Tests/LightingPerformance/Run-LightingPerformance.ps1 -Full -RimWorldPath $game

## Manual smoke tests

- Check that a rendered frame advances and that a noncurrent map produces no visual uploads.

## Rollback risks

- Revert diagnostics and their harness readers together.

## Progress

- Recorded matching baseline DLL identities, full gate runs and five independent crossing launches. Added opt-in nested timings, allocation control and counter snapshots.

## Decision log

- Use elapsed Stopwatch time for stage attribution. On 1.6 the allocation positive control returns zero, so the measured managed-heap delta cannot be interpreted as allocated bytes.

## Outcomes / Retrospective

- See [baseline runs](../../verification/issue-4/baseline/README.md) and [eager/lazy attribution](../../verification/issue-4/diagnostics/README.md). The capture and intersection results justified the empty-cell fast path and lane-bin experiment.
