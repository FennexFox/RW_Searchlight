# Directed Searchlights

These instructions apply throughout the RimWorld mod unless a nearer `AGENTS.md` overrides them. Read the guide for the part you change:

- [README.md](README.md) for player-facing behavior, building and packaging
- [Source/README.md](Source/README.md) before changing code
- [Tests/README.md](Tests/README.md) and the `README.md` in a test folder, where there is one, before running or changing that test
- [docs/README.md](docs/README.md) for current status, plans and verification records

Update these guides in the same change when what they describe changes.

## Rules for changes

- Create Unity meshes and textures only in the main-thread draw call.
- Targeting, alerts and sweep code must not depend on rendering.
- When changing state kept per map, check despawn, power loss and map removal.
- Saves made with version 0.1.0 or later must keep loading in every later version, with each light's settings intact. When renaming or removing a saved field, an enum value or a Def, add code that reads the old one, and check it with a save made by the released version. Saves from before 0.1.0 need no support.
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

Run `.\build.ps1` in PowerShell from the repository root after changing code in `Source`. It builds the DLL and packages the mod. After changing only Defs, languages, textures or shaders, run `.\package.ps1`. The mod supports RimWorld 1.7 only. [README.md](README.md#build) covers other game locations, Harmony and releases.

The game loads and the runners test only `dist/DirectedSearchlights`, which `.\install.ps1` links into the game's `Mods` folder. Keep the repository itself outside `Mods`. The runners reject an outdated package and a second mod with the same package ID. The version is `modVersion` in `About/About.xml`, and the DLL takes it from there. Game, Harmony and optional-mod assemblies are references only and are not distributed.

## Choose verification by change

Set `$game` to the same RimWorld installation used for the build. Build or package first.

| Change | Check from the repository root |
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
