# Phase 02: Build visual geometry on demand

## Goal

- Coalesce visual changes into one mesh build at the next visible draw.

## Scope

- Keep authoritative pose, bounds, cover, hard clipping and receiver sampling on the simulation path.

## Non-goals

- Approximate geometry, gameplay throttling and multithreading.

## Affected files

- BeamField, finite-lens bounds and geometry and visual fixtures.

## Implementation steps

- Move visual lane generation, sorting and mesh data construction behind camera culling. Use the most recent coherent snapshot; make power loss and despawn invalidate visibility.

## Acceptance criteria

- Verify zero offscreen builds and uploads, correct first-visible geometry after several ticks, and matching gameplay samples independent of camera state.

## Validation commands

- Tests/LightingPerformance/Run-LightingPerformance.ps1 -Full -RimWorldPath $game

## Manual smoke tests

- Move the camera away and back, pause, switch maps and restart a light.

## Rollback risks

- Keep the original geometry algorithm and revert the scheduling change as a unit.

## Progress

- Not started.

## Decision log

- No decisions recorded yet.

## Outcomes / Retrospective

- Not completed yet.
