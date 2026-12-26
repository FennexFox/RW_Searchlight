# Documentation

## Current status

The mod supports RimWorld 1.7. It requires Harmony. A beam lights the pawns it
reaches.

- The light is a cone from the lamp's height down to the aim point. A shader draws
  it on the ground and on pawns, with soft shadow edges.
- The tower is drawn tall, and its visible beam starts at the raised lamp.
- The [pull request #55 result](verification/pr-55/README.md) holds the latest full
  performance run. The [issue #12 result](verification/issue-12/README.md) compares
  the drawing cost with the build before it.
- Until Gun Turrets is researched, a pawn operates a light that tracks. The
  [issue #36 result](verification/issue-36/README.md) has the checks.
- With Combat Extended, lit hostiles are easier to suppress. The
  [issue #30 result](verification/issue-30/README.md) has the measured effect.
- The performance limits are defined in the
  [performance harness guide](../Tests/LightingPerformance/README.md).
- The checks with Combat Extended passed on 17.8.0.0, its first stable release for
  RimWorld 1.7. The [Combat Extended 17.8 result](verification/ce-17.8/README.md)
  also describes a bug in CE that lets some gunfire suppress nobody.

## Workshop page

Drafts of the text for the Steam Workshop page, in Steam's markup: [English](workshop/description-en.txt)
and [Korean](workshop/description-ko.txt). Keep them in step. Each image marker
names a file in `dist/workshop`, which Git ignores. Replace the markers with the uploaded images before posting.

## Plans

Plans keep the scope and decisions as they were made. Results are in the
verification records.

| Plan | Status |
| --- | --- |
| [Searchlights MVP](plan/searchlights/00-master-plan.md) | Complete on RimWorld 1.6 |
| [Alerts, target sharing and per-cell lighting](plan/post-mvp/00-master-plan.md) | Complete. Pawn-centered lighting replaced the full per-cell field |
| [Pawn and cover shadows](plan/partial-shadows/00-master-plan.md) | Complete |
| [Performance of pawn cover, issue #4](plan/issue-4/00-master-plan.md) | Limits met on 1.7.5041 |

## Verification records

| Record | Contents |
| --- | --- |
| [Combat Extended 17.8 result](verification/ce-17.8/README.md) | CE checks on its first stable release for 1.7, rounds needed compared with 17.0, and a CE bug in suppression |
| [Pull request #55 result](verification/pr-55/README.md) | Beam buffers released when a save is loaded, and the current full performance run |
| [Issue #47 result](verification/issue-47/README.md) | Sleeping, dormant and fleeing hostiles: what lights pick, release and keep, and the cost |
| [Issue #39 result](verification/issue-39/README.md) | Walking speed of lit hostiles before and after the fix, with and without Combat Extended |
| [Control box result](verification/control-box/README.md) | The control box on the operator's side: directions, night, walls, previews and blueprints |
| [Issue #36 result](verification/issue-36/README.md) | The operator until Gun Turrets is researched: modes, rotations, saves and the end of the research |
| [Issue #30 result](verification/issue-30/README.md) | Suppression of lit hostiles with Combat Extended: cases, and rounds needed at each multiplier |
| [Issue #35 result](verification/issue-35/README.md) | Rotation, first aim, reinstalling the turret, the operator's cell and gravship landings |
| [Issue #31 result](verification/issue-31/README.md) | The turret's icon, placement preview and blueprint with its head, beside the tower |
| [Issue #27 result](verification/issue-27/README.md) | Concentrate gathers lights: choice of target, moves, stability beside Spread, and cost |
| [Issue #26 result](verification/issue-26/README.md) | The mark over detected hostiles: captures by day, by night, on snow and zoomed out |
| [Issue #13 result](verification/issue-13/README.md) | Tall tower art, the beam from the raised lamp, and the lamp height comparison |
| [Issue #12 result](verification/issue-12/README.md) | Cone of light, soft shadows, light on pawns, postures and roofs past walls: checks, drawing cost and a full performance run |
| [Issue #11 result](verification/issue-11/README.md) | Shadow length from height and tower light over walls: light in game, CE accuracy, pawn heights and rendered frames |
| [Issue #10 result](verification/issue-10/README.md) | Removal of the endpoint mode: loading of older saves, CE checks and comparison with the previous build |
| [Issue #9 result](verification/issue-9/result/README.md) | Last full run measured against endpoint lighting, CE checks, and a direct comparison of light, targets and saves with the previous build |
| [Issue #9 baseline](verification/issue-9/baseline/README.md) | Full performance run taken before issue #9 |
| [Issue #4 on 1.7.5041](verification/issue-4/5041/README.md) | Earlier full run, CE checks and default-mode checks |
| [Issue #4 on 1.7.5028](verification/issue-4/5028/README.md) | Profiling and the optimizations tried |
| [Issue #4 candidate](verification/issue-4/candidate/README.md), [baseline](verification/issue-4/baseline/README.md), [stage timings](verification/issue-4/diagnostics/README.md), [rendered frames](verification/issue-4/frames/README.md), [regression](verification/issue-4/regression/README.md) | Earlier 1.6 and 1.7 measurements |
| [Pawn lighting and shadows](verification/partial-shadows/README.md) | Measured light at pawns, and the cells CE samples |
| [Lighting modes](verification/illumination/README.md) | Glow-grid adapter, save migration and the earlier full-field results |
| [Target sharing and alerts](verification/coordination/README.md) | Assignment, notifications and save migration |
| [Power balance](verification/power-balance.md) | Power draw compared with vanilla lights, and the tower's provisional values from issue #11 |
| [MVP on 1.6](verification/mvp-1.6/README.md) | First release, including early CE and Atmosphere Overhaul results |

The commands for each kind of change are in [AGENTS.md](../AGENTS.md#choose-verification-by-change).
The [source guide](../Source/README.md) describes the code. The
[test guide](../Tests/README.md) has advice for all harnesses, and these have their own
guides: [coordination](../Tests/Coordination/README.md),
[scenarios](../Tests/Scenarios/README.md), [lighting](../Tests/Lighting/README.md),
[CE optics](../Tests/Optics/README.md) and
[lighting performance](../Tests/LightingPerformance/README.md).
