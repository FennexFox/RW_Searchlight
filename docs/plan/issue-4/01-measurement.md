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

- Not started.

## Decision log

- No decisions recorded yet.

## Outcomes / Retrospective

- Not completed yet.
