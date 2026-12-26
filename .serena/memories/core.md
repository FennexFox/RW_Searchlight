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
- Several sessions can share this checkout. Check the branch and `git status` before editing or building, and leave others' changes alone.
- `CompSearchlightOperator` must stay a subclass of `CompMannable`. Hostile AI picks that exact type and casts it to `Building_TurretGun`.
- `CanScan` and `IsOperating` do not mean "has an operator". Anything that detects, tracks or turns must ask `CanTrack` or `IsOperated`.
- Aim headings are compass directions on a map and relative to `Rotation` off it. `DeSpawn` and `SpawnSetup` convert them (`TurnAim`), so new heading state must join in.
- A minified light still ticks. Return early when it is not spawned.
- Automatic detection must check `IsAwake` as well as `IsDetectableHostile`. Only a target chosen by hand is kept while it sleeps or is dormant.
- Loading a save or leaving for the main menu calls `SearchlightMap.Dispose`, not `MapRemoved` or `DeSpawn`. Unmanaged resources must be released on all three paths.
- `Building_Searchlight` is a partial class: main file, `SearchlightCoordinationUI.cs`, `SearchlightSweepUI.cs`. The tower subclass is at the end of the main file.

## Further memories

- Light, shadows, drawing or line of sight, including which copies of the same math must change together: `mem:optics`
- Choosing and running game harnesses, and telling known flaky failures from regressions: `mem:testing`
- Conventions for editing these memories: `mem:memory_maintenance`
