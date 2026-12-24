# Directed Searchlights

These instructions apply throughout the RimWorld mod unless a nearer `AGENTS.md` overrides them. Start with [README.md](README.md) for player-facing behavior and [the documentation index](docs/README.md) for current status, plans and verification records.

## Where to make changes

- `Source/Building_Searchlight.cs` owns the lamp's operating state, aim, power draw, endpoint light and saved settings. Preserve existing Scribe keys and check defaults against both new buildings and older saves.
- `Source/SearchlightMap.cs` owns per-map registration and drawing. `Source/ShadowCasters.cs` tracks things that can cast a shadow and marks affected beams. `Source/TargetCoordinator.cs` manages target assignment and reservations, and `Source/DetectionAlerts.cs` manages notifications. Check despawn, power loss and map removal when changing map-owned state.
- `Source/BeamGrid.cs` contains geometry and grid traversal. `Source/BeamField.cs` owns one lamp's beam optics: pose, blockers, shadows, light samples and line of sight. Ticks update it. `Source/BeamRenderer.cs` reads that state and builds, uploads and draws the mesh. Create Unity meshes and textures only in its main-thread draw call.
- Targeting, alerts and sweep code must not use `BeamRenderer`.
- `Source/BeamLightingMap.cs` keeps each lamp's samples and works out the brightest value per cell. `Source/LightingIntegration.cs` holds the only copy of those values, and the glow getter reads it under a lock.
- `Source/OpticsProfiler.cs` and its call sites compile only with `OPTICS_PROFILER`. Put new call sites inside `#if OPTICS_PROFILER`. Profiled runs build their own DLL through `Tests/DiagnosticBuild.ps1`, and `package.ps1` rejects one that contains the profiler.
- Edit building Defs in `Defs`. Keep player-facing strings synchronized in `Languages/English` and `Languages/Korean`.

## Behavior to preserve

- A tower can detect an unroofed enemy behind cover. The beam still stops at walls and closed doors. Test target acquisition, beam clipping and actual ground illumination separately.
- Tracking uses the pawn's progress between cells. Keep the existing pan and tilt limits when changing how aim is updated.
- A powered light with **Activate on detection** can scan while its beam is off and its draw is zero. **Night only** also gates scanning. With Atmosphere Overhaul active, the schedule follows the local solar horizon.
- Harmony is required. New games start in precise mode, and saves without a lighting mode use endpoint mode. Keep both modes working. `Source/LightingIntegration.cs` patches `GlowGrid` at startup. If a patched method changes, it logs an error and the game stays in endpoint mode.
- Endpoint mode uses one vanilla glower at the reached endpoint. In precise mode the finite-lens sampler publishes only reached pawn cells (CE also samples their clipped 3×3 neighborhoods). Overlapping searchlights use the maximum. For ground illumination, sample `GroundGlowAt` with sky light excluded and allow the glow grid to refresh. Combat Extended samples neighboring cells for combat glow. See the [lighting verification record](docs/verification/illumination/README.md).

## Build and package

Run PowerShell from the mod root. `build.ps1` reads the selected installation's `Version.txt` and accepts RimWorld 1.7. The supported target uses .NET 10 and [the shared C# project](Source/DirectedSearchlights.csproj). The 1.6 package has been removed. Its verification reports remain as history.

```powershell
.\build.ps1
.\build.ps1 -RimWorldPath 'D:\Games\RimWorld-1.7'
.\package.ps1
```

The second command illustrates an alternate installation. The build finds Harmony in that game's `Mods/Harmony` or the Steam Workshop folder. Otherwise pass `-HarmonyPath`. `package.ps1` writes the release copy to the gitignored `dist/DirectedSearchlights`. Do not put that copy in the game's `Mods` folder beside this checkout, because the runners reject a second mod with the same package ID. For changes to shared runtime code, rebuild the supported 1.7 DLL against the selected 1.7 game installation when available. Game, Harmony and optional-mod assemblies are references only.

## Choose verification by change

Set `$game` to the same RimWorld installation used for the build.

| Change | Check from the mod root |
| --- | --- |
| Beam math or grid traversal | `dotnet run --project Tests/Geometry/GeometryTests.csproj -c Release` |
| Tracking, standby, power or save/load | `Tests/Scenarios/Run-Scenarios.ps1 -RimWorldPath $game` |
| Target sharing, reservations or alerts | `Tests/Coordination/Run-Coordination.ps1 -RimWorldPath $game` |
| Rendered beam shape or clipping | `Tests/Visual/Run-Visual.ps1 -RimWorldPath $game` |
| Per-cell illumination, migration and new-game default | `Tests/Lighting/Run-Lighting.ps1 -RimWorldPath $game` with `-Mode precise`, `-Mode legacy` and `-Lifecycle`; add `-PreciseLighting` to the coordination and visual runners |
| Pawn attenuation, wall clipping and overlapping lights | `Tests/Lighting/Run-Lighting.ps1 -RimWorldPath $game -PawnShadows` |
| Lighting performance | `Tests/LightingPerformance/Run-LightingPerformance.ps1 -RimWorldPath $game -Full`. [Limits](Tests/LightingPerformance/README.md) are in added ms per tick |
| CE lighting or night vision | `Tests/Optics/Run-Optics.ps1 -RimWorldDir $game` with a compatible CE installation |
| Game startup or optional-mod integration | `Tests/Runtime/Run-Runtime.ps1 -RimWorldDir $game` with the relevant `-Case` |
| Packaged assembly, Defs, languages or textures | `package.ps1`, which runs `Tests/VerifyPackage.ps1` on `dist/DirectedSearchlights` |

For the coordination check, build the DLL first. The runner uses this checkout in the selected game's Mods folder, staging a temporary junction when needed, and checks the loaded assembly's MVID in every phase.

Use the existing harness runners and their isolated save-data profiles. Keep the player's saves, active mod list and configuration intact. Report the commands, game version, relevant mod versions and observed results. Identify any target that could only be built or could not be exercised.

## Working together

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
