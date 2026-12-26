# Results with Combat Extended 17.8.0.0

Measured on 2026-12-26, the day Combat Extended (CE) released its first stable version for RimWorld 1.7. The earlier CE checks used a 17.0 development build. Nothing in this mod had to change.

| Item | Value |
| --- | --- |
| DLL | Commit `40db872`, MVID `6b61ccff-4613-4155-980c-932aa74ea1e6`, SHA-256 `1176123dc453c963d0996123e3661b1442959de9e64e45cee8936389f94d0bca` |
| Game | RimWorld 1.7.5041 rev1065, Harmony 3.0.5.0 |
| Combat Extended | 17.8.0.0 from the Workshop, build `cd924e57da`. GitHub calls the release `v1.7.8.0` |

## Compared in the code

The release is 147 commits after the development build at `ecf1f16dc`. These did not change:

- `LightingTracker`, which reads the ground glow
- `CompSuppressable`, `SuppressionUtility` and the `Suppressability` stat, which this mod patches
- `JobDefExtensionCE`, which tells crouching jobs

`CE_Utility.GetLightingShift` is also the same, although its file changed. CE patches neither `GlowGrid` nor `StatPart_Glow`.

## Checks

All passed, and the game's log named CE 17.8.0.0 in each run:

| Runner | Cases |
| --- | --- |
| `Run-Runtime.ps1` | `ce` |
| `Run-Optics.ps1` | Default ([output](optics.txt)), `-Check Suppression` ([output](suppression.txt)), `-Check Walk` ([output](walk-ce.txt)), `-Check Gunfire` ([output](gunfire.txt), after the fix below) |
| `Run-Lighting.ps1 -Case ce` | Default, `-Gameplay`, `-PawnShadows`, `-Heights` |
| `Run-Visual.ps1` | `-CombatExtended`. The harness checked the captures. Nobody looked at them |

Not run: the cases without CE, Atmosphere Overhaul together with CE, `-Check Settings` and the lighting performance run.

## Rounds needed

Medians for one rifle until the hostile hunkers down, measured as for [issue #30](../issue-30/README.md):

| Condition | Same gunfire, 17.0 | Same gunfire, 17.8 | Real shooters, 17.0 | Real shooters, 17.8 |
| --- | ---: | ---: | ---: | ---: |
| No light | 36 | 36 | 36 | 36 |
| Light, 1.0 | 36 | 36 | 39 | 36 |
| Light, 1.25 | 24 | 24 | 28.5 | 24 |
| Light, 1.5 | 18 | 18 | 18 | 18 |
| Light, 2.0 | 12 | 12 | 12 | 14 |

## Gunfire that suppresses nobody

The first two gunfire runs were not usable. One stopped with an error, because an ancient turret of the random map had joined the fight. In the other, the target was not suppressed at all for several trials in a row, with and without the light.

The second problem is in CE, in both versions. To find the pawns near a round, `ThingsTrackingModel.ThingsNearSegment` searches a list sorted by x coordinate. The search can end next to the right entry without looking at it, and then finds nobody. Whether that happens depends on where all the pawns of the map are. In four trials caught this way, CE never tried to suppress the target. Repeating the search outside the game with the positions from those trials missed the target in every step. With only the target and the shooters on the map it always found it.

In a real game some gunfire can therefore fail to suppress a hostile, lit or not. This mod does not work around it. It is reported as [CombatExtended#4904](https://github.com/CombatExtended-Continued/CombatExtended/issues/4904).

`-Check Gunfire` now removes other pawns and turrets before each trial and ignores rounds of anyone else. The numbers above come from a run with this fix, in which all 480 trials suppressed the target.
