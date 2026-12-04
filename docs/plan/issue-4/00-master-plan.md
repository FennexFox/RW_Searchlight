# Whole-tick cost of pawn cover

## Issue Target And Scope Summary

- Issue target: #4
- Title: Whole-tick cost of pawn cover
- Source plan: [issue #4](https://github.com/FennexFox/RW_Searchlight/issues/4) and the partial-shadow verification record.
- Scope: Reduce whole-simulation tick time while preserving finite-lens gameplay and rendered shadows on RimWorld 1.7. Measurements from 1.6 are retained for historical comparison.

## Strategy

- Profile the eager implementation, separate simulation from visible-frame work, and use measured remaining costs to select independent optimizations.

## Phase Order

1. [Attribute optics and rendering costs](01-measurement.md)
2. [Build visual geometry on demand](02-visibility.md)
3. [Qualify behavior and release timing](03-verification.md)

## Phase Dependencies

- Phase 1 has no phase dependency beyond resolved issue context.
- Phase 2 depends on completion and validation of phase 1.
- Phase 3 depends on completion and validation of phase 2.

## Source Of Truth Decisions

- `00-master-plan.md` is the phased implementation plan source of truth.
- Phase files in this directory define phase-local scope and validation.
- Earlier monolithic plans are input material only unless explicitly retained.
- Resume from the [1.7 verification record](../../verification/issue-4/candidate/README.md). The full run for runtime `169a161` and harness `8005717` finished. For subsequent runs, retain the raw output and record the game build, loaded MVID, fixture status and threshold result before starting another measurement.

## Global Validation Expectations

- Tests/LightingPerformance/Run-LightingPerformance.ps1 -Full -RimWorldPath $game

## Known Risks And Assumptions

- Whole-tick measurements include unrelated simulation. Rendered frame intervals require a running, drawable window. Compare modes within the same build and record exact workload, seed and assembly identity.
