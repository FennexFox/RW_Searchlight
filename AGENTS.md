# Directed Searchlights

These instructions apply throughout the RimWorld mod unless a nearer `AGENTS.md` overrides them. Read the guide for the part you change:

- [README.md](README.md) for player-facing behavior, building and packaging
- [Source/README.md](Source/README.md) before changing code
- the `README.md` in a test folder, where there is one, before running or changing that test
- [docs/README.md](docs/README.md) for current status, plans and verification records

Update these guides in the same change when what they describe changes.

## Rules for changes

- Create Unity meshes and textures only in the main-thread draw call.
- Targeting, alerts and sweep code must not depend on rendering.
- When changing state kept per map, check despawn, power loss and map removal.
- Saving and loading within the current version must keep working. The mod is unreleased, so saves from earlier versions need no support and no migration code.
- Shipped builds must not contain the optics profiler. Put its call sites inside `#if OPTICS_PROFILER`.
- Keep player-facing strings synchronized in `Languages/English` and `Languages/Korean`.

## Behavior to preserve

- A tower can detect an unroofed enemy behind cover. The turret's beam stops at walls and closed doors. The tower's light passes over them, leaves a dark strip behind, does not enter roofed cells past them, and stops at natural rock. A roof past a wall shades the ground behind it like a wall. Test target acquisition, beam clipping and actual ground illumination separately.
- The light is a cone from the lamp's height down to the aim point. It passes above the ground near the lamp, thins out past the aim point and ends at twice the aim distance. A pawn is lit by the share of its body that is inside the cone. The drawn ground and the light on pawns follow the same cone.
- Tracking uses the pawn's progress between cells. Keep the existing pan and tilt limits when changing how aim is updated.
- Sleeping and dormant hostiles are not detected: no lock, no alert and no wake-up of a light on standby. Hostiles fleeing in panic are lit only while a light detects no other. A target chosen by hand stays in both cases.
- A powered light with **Activate on detection** can scan while its beam is off and its draw is zero. **Night only** also gates scanning. With Atmosphere Overhaul active, the schedule follows the local solar horizon.
- Until Gun Turrets is researched, Sweep and Automatic turn, detect, track and alert only while a pawn operates the light. **Activate on detection** also needs the operator, in every mode. A fixed light that is always on or night only works unattended. When its operator leaves, a light in Sweep or Automatic that is always on or night only stays lit on its last aim. One set to **Activate on detection** goes dark. Both release their target. After the research nothing needs an operator.
- A beam lights only the pawns it reaches. With Combat Extended it also lights the reached cells around them. Overlapping searchlights use the maximum. When testing ground light, exclude sky light and let the glow grid refresh first.
- With Combat Extended, light from searchlights makes gunfire suppress a hostile more easily, by the glow they add on the pawn's own cell. Light alone never suppresses anyone. Without Combat Extended nothing changes.
- Light from searchlights never changes how fast a hostile walks. The sky and other lamps do, and searchlights still help everyone else.
- Harmony is required. If patching the game's lighting fails, the mod logs an error, draws the beams without lighting anything, and says so in the settings window.

## Build and package

Run `.\build.ps1` and then `.\package.ps1` in PowerShell from the mod root. The mod supports RimWorld 1.7 only. [README.md](README.md#build) covers other game locations and Harmony. Rebuild the DLL after changing code in `Source`.

Do not put the packaged copy from `dist` in the game's `Mods` folder beside this checkout. The runners reject a second mod with the same package ID. Game, Harmony and optional-mod assemblies are references only and are not distributed.

## Choose verification by change

Set `$game` to the same RimWorld installation used for the build. Build the DLL first.

| Change | Check from the mod root |
| --- | --- |
| Beam math or grid traversal | `dotnet run --project Tests/Geometry/GeometryTests.csproj -c Release` |
| Tracking, standby, power or save/load | `Tests/Scenarios/Run-Scenarios.ps1 -RimWorldPath $game` |
| Rotation, placement or reinstalling | `Tests/Scenarios/Run-Scenarios.ps1 -RimWorldPath $game -Placement` |
| The operator or the Gun Turrets research | `Tests/Scenarios/Run-Scenarios.ps1 -RimWorldPath $game -Operator` |
| Target sharing, reservations or alerts | `Tests/Coordination/Run-Coordination.ps1 -RimWorldPath $game` |
| Rendered beam shape or clipping | `Tests/Visual/Run-Visual.ps1 -RimWorldPath $game` |
| Light on pawns, shadows, or a failed lighting patch | `Tests/Lighting/Run-Lighting.ps1 -RimWorldPath $game` with the switches in [its guide](Tests/Lighting/README.md) |
| Lighting performance | `Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full`. Its limits are in [its guide](Tests/LightingPerformance/README.md) |
| CE lighting or night vision | `Tests/Optics/Run-Optics.ps1 -RimWorldDir $game` with a compatible CE installation |
| Suppression with CE | `Tests/Optics/Run-Optics.ps1 -RimWorldDir $game -Check Suppression`, and `-Check Gunfire` when the strength of the effect changes |
| Walking speed in the light | `Tests/Optics/Run-Optics.ps1 -RimWorldDir $game -Check Walk`, also with `-WithoutCombatExtended` |
| Game startup or optional-mod integration | `Tests/Runtime/Run-Runtime.ps1 -RimWorldDir $game` with `-Case vanilla`, `ce`, `ao` or `both` |
| Packaged assembly, Defs, languages or textures | `package.ps1`, which also verifies the packaged copy |

Use the existing harness runners and their isolated save-data profiles. Keep the player's saves, active mod list and configuration intact. Report the commands, game version, relevant mod versions and observed results. Identify any target that could only be built or could not be exercised.

## Working together

Start branches from `develop` and open pull requests against `develop`. `master` only receives merges from it.

Keep changes scoped and preserve unrelated worktree edits. Do not run builds or harnesses at the same time when they write to the same outputs or staging junction.

This section is the user's standing, explicit request to use subagents in this repository; no further request is needed. Delegate to the named role when a task needs a search across several files, a game API comparison, or a separate compatibility fixture. Handle single-file edits and quick lookups directly.

Delegate bounded, independent questions, such as comparing a game API across versions or running a separate compatibility fixture. The main session splits the work, decides what evidence is needed, combines the results and runs the final checks. It also keeps decisions that cross sources or change simulation semantics.

The repository defines the same roles for each tool, with the model and reasoning effort set in each file: [`.codex/agents`](.codex/agents) for Codex and [`.claude/agents`](.claude/agents) for Claude Code.

| Role | Use for |
| --- | --- |
| `lookup` | Finding files, symbols and usages, extraction, inventories and simple log classification |
| `analyst` | A clear question over a narrow set of evidence, or a very small, fully specified edit |
| `implementer` | Ordinary implementation, refactoring, tests and debugging in a bounded area. The default for code changes |
| `implementer-deep` | A well-scoped task where `implementer` fell short or several causes or designs must be compared |
| `integrator` | Broad changes across subsystems, API or abstraction choices with wide effects, or repeated missed context |
| `specialist` | Stubborn cross-cutting bugs, complex migrations and subtle stateful behavior beyond `integrator` |

Start with the cheapest role that can do the task reliably. When a result falls short, use `implementer-deep` if it needed more checking and `integrator` if it missed context. When a tool or model is unavailable, keep the same division of work with what is available. Change a role in both folders together.
