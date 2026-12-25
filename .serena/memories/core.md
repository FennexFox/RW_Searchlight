# Core

Directed Searchlights: RimWorld 1.7-only C# mod, Harmony required, Combat Extended (CE) and Atmosphere Overhaul optional. Unreleased.

## Sources of truth

- `AGENTS.md`: change rules, behavior to preserve, change-to-check table, agent roles. Binding.
- `Source/README.md`: architecture and file map. Read before any code change.
- `docs/README.md`: current status and index of plans and records. `docs/plan` is historical: endpoint lighting, RimWorld 1.6 and save migration in it are removed, not pending.
- Guides change in the same commit as the behavior they describe.

## Invariants easy to miss

- No migration code; save/load within the current version must work.
- `Assemblies/DirectedSearchlights.dll` is tracked: rebuild and include it when `Source` changes.
- The checkout is the installed mod. A second copy with the same package ID (e.g. from `dist`) in `Mods` breaks the runners.
- Target sharing, detection alerts and the sweep editor are intended features, not trim candidates.
- `Building_Searchlight` is a partial class: main file, `SearchlightCoordinationUI.cs`, `SearchlightSweepUI.cs`. The tower subclass is at the end of the main file.

## Further memories

- Light, shadows, drawing or line of sight, including which copies of the same math must change together: `mem:optics`
- Choosing and running game harnesses, and telling known flaky failures from regressions: `mem:testing`
- Conventions for editing these memories: `mem:memory_maintenance`
