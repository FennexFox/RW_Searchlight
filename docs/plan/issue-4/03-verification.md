# Phase 03: Qualify behavior and release timing

## Goal

- Qualify the candidate against release timing and lighting behavior.

## Scope

- Both game builds, vanilla and compatible 1.6 Combat Extended.

## Non-goals

- Visible quality reduction and speculative caching.

## Affected files

- Tests/Lighting, Tests/LightingPerformance, Tests/Visual and verification records.

## Implementation steps

- Run the release gate and crossings separately. If measurements warrant additional changes, measure cover discovery, intersection, invalidation or allocation independently before adoption.

## Acceptance criteria

- Ten lamps must have paired median overhead below 10% and p95 below 20% in each of the four release workloads on each supported version. Record any missed thresholds.

## Validation commands

- Tests/LightingPerformance/Run-LightingPerformance.ps1 -Full -RimWorldPath $game

## Manual smoke tests

- Check door movement, pawn pickup/drop, inward tracking, power recovery and map unload with the existing isolated profiles.

## Rollback risks

- Revert individual experiments that fail accuracy or show no repeatable improvement.

## Progress

- Not started.

## Decision log

- No decisions recorded yet.

## Outcomes / Retrospective

- Not completed yet.
